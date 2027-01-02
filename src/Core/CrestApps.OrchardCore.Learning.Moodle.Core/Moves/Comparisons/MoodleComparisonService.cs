using CrestApps.Core;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Records;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Accepts the differences a comparison found, and signs a comparison off.
/// </summary>
public sealed class MoodleComparisonService : IMoodleComparisonService
{
    private const string LockName = "MoodleComparison_";
    private const int BatchSize = 200;
    private const int PageSize = 50;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IImportLedger _ledger;
    private readonly IImportRunStore _runs;
    private readonly IMoodleRunStore _work;
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleReviewService _reviews;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleComparisonService"/> class.
    /// </summary>
    /// <param name="ledger">The ledger, which has what a comparison found.</param>
    /// <param name="runs">The runs.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="reviews">Keeps the signatures.</param>
    /// <param name="locks">Keeps two changes apart.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="clock">The clock.</param>
    public MoodleComparisonService(
        IImportLedger ledger,
        IImportRunStore runs,
        IMoodleRunStore work,
        IMoodleSourceStore sources,
        IMoodleReviewService reviews,
        IDistributedLock locks,
        ISession session,
        IClock clock)
    {
        _ledger = ledger;
        _runs = runs;
        _work = work;
        _sources = sources;
        _reviews = reviews;
        _locks = locks;
        _session = session;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task AcceptKnownAsync(ImportRun run, string kind, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(plans);

        var found = plans
            .SelectMany(plan => plan.Parts.Select(part => (part.Kind, part.Plan)).Prepend((Kind: kind, Plan: plan)))
            .Where(pair => pair.Plan.Outcome == ImportOutcome.Conflict && IsOpen(pair.Plan.Reason))
            .ToList();

        if (found.Count == 0)
        {
            return;
        }

        var siteKey = GetSiteKey(run);
        var known = await ReadAcceptancesAsync(found.Select(pair => MoodleAcceptance.GetRecordKey(siteKey, pair.Kind, pair.Plan.Record.Id)), cancellationToken);

        foreach (var (partKind, plan) in found)
        {
            if (known.GetValueOrDefault(MoodleAcceptance.GetRecordKey(siteKey, partKind, plan.Record.Id)) is { } acceptance && acceptance.Covers(plan.Reason))
            {
                plan.Reason = ToAccepted(plan.Reason);
            }
        }
    }

    /// <inheritdoc/>
    public async Task<ImportRun> FindLastAsync(string sourceSystem, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceSystem);

        return await FindAsync(MoodleConstants.ComparisonImporter, run => run.SourceSystem == sourceSystem && run.Status != ImportRunStatus.Canceled, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, MoodleAcceptance>> FindAcceptancesAsync(ImportRun run, IReadOnlyCollection<ImportLedgerEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(entries);

        var siteKey = GetSiteKey(run);
        var keys = entries
            .Where(entry => entry.Reason?.Code == MoodleComparisonReasons.Accepted)
            .ToDictionary(entry => entry.ItemId, entry => MoodleAcceptance.GetRecordKey(siteKey, entry.SourceKind, entry.SourceId), StringComparer.Ordinal);
        var found = await ReadAcceptancesAsync(keys.Values, cancellationToken);

        return keys
            .Where(pair => found.ContainsKey(pair.Value))
            .ToDictionary(pair => pair.Key, pair => found[pair.Value], StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public Task<int?> AcceptAsync(ImportRun run, IReadOnlyCollection<ExternalRecordKey> records, ImportLedgerQuery query, string explanation, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrWhiteSpace(explanation);

        return ChangeAsync(
            run,
            async () =>
            {
                records ??= await ListOpenAsync(run, query, cancellationToken);

                return await ChangeEntriesAsync(
                    run,
                    records,
                    entry => IsOpen(entry.Reason),
                    async (entry, acceptance) =>
                    {
                        acceptance ??= new MoodleAcceptance
                        {
                            ItemId = UniqueId.GenerateId(),
                            SiteKey = GetSiteKey(run),
                            SourceKind = entry.SourceKind,
                            SourceId = entry.SourceId,
                        };
                        acceptance.Code = entry.Reason.Code;
                        acceptance.Values = entry.Reason.Values ?? [];
                        acceptance.Explanation = explanation.Trim();
                        acceptance.UserId = userId;
                        acceptance.AcceptedUtc = _clock.UtcNow;
                        await _session.SaveAsync(acceptance, collection: MoodleConstants.MoveCollectionName, cancellationToken: cancellationToken);

                        return ToAccepted(entry.Reason);
                    },
                    cancellationToken);
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<int?> WithdrawAsync(ImportRun run, IReadOnlyCollection<ExternalRecordKey> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(records);

        return ChangeAsync(
            run,
            () => ChangeEntriesAsync(
                run,
                records,
                entry => entry.Reason is { Code: MoodleComparisonReasons.Accepted, Values: [{ Length: > 0 }, ..] },
                (entry, acceptance) =>
                {
                    if (acceptance is not null)
                    {
                        _session.Delete(acceptance, MoodleConstants.MoveCollectionName);
                    }

                    return Task.FromResult(new ImportReason(entry.Reason.Values[0], entry.Reason.Values[1..]));
                },
                cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<string> FindSignOffErrorAsync(ImportRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run is not { Importer: MoodleConstants.ComparisonImporter, Status: ImportRunStatus.Completed })
        {
            return MoodleSignOffErrors.NotFinished;
        }

        if ((await _reviews.FindAsync(GetSiteKey(run), cancellationToken))?.FindSignOff(run.ItemId) is not null)
        {
            return MoodleSignOffErrors.AlreadySigned;
        }

        // A run that began after it, finished or not, may have changed what it compared.
        var moved = await FindMoveAsync(run.SourceSystem, cancellationToken);

        if (moved?.CreatedUtc > run.CreatedUtc || (await FindLastAsync(run.SourceSystem, cancellationToken))?.ItemId != run.ItemId)
        {
            return MoodleSignOffErrors.Outdated;
        }

        return MoodleComparisonCounts.Of(await _ledger.GetTotalsAsync(run.ItemId, cancellationToken), []).Any(counts => counts.Open > 0) ? MoodleSignOffErrors.OpenDifferences : null;
    }

    /// <inheritdoc/>
    public async Task<string> SignOffAsync(ImportRun run, string name, string note, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var error = MoodleSignOffErrors.Busy;

        await LockedAsync(
            run,
            async () =>
            {
                if ((error = await FindSignOffErrorAsync(run, cancellationToken)) is not null)
                {
                    return;
                }

                var signOff = await CreateSignOffAsync(run, cancellationToken);

                signOff.Name = name.Trim();
                signOff.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
                signOff.UserId = userId;
                signOff.SignedUtc = _clock.UtcNow;

                if (await _reviews.ChangeAsync(GetSiteKey(run), review => review.SignOffs.Add(signOff), cancellationToken) is null)
                {
                    error = MoodleSignOffErrors.Busy;
                }
            });

        return error;
    }

    /// <inheritdoc/>
    public async Task<int> ForgetAsync(IReadOnlyCollection<ImportLedgerEntry> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        var acceptances = await ReadAcceptancesAsync(records.Select(entry => MoodleAcceptance.GetRecordKey(GetSiteKey(entry.SourceSystem), entry.SourceKind, entry.SourceId)), cancellationToken);

        foreach (var acceptance in acceptances.Values)
        {
            _session.Delete(acceptance, MoodleConstants.MoveCollectionName);
        }

        return acceptances.Count;
    }

    private static string GetSiteKey(ImportRun run)
        => GetSiteKey(run.SourceSystem);

    private static string GetSiteKey(string sourceSystem)
        => sourceSystem[(MoodleConstants.Importer.Length + 1)..];

    private static bool IsOpen(ImportReason reason)
        => reason is not null && MoodleComparisonReasons.Open.Contains(reason.Code, StringComparer.Ordinal);

    private static ImportReason ToAccepted(ImportReason reason)
        => new(MoodleComparisonReasons.Accepted, [reason.Code, .. reason.Values ?? []]);

    private async Task<MoodleSignOff> CreateSignOffAsync(ImportRun run, CancellationToken cancellationToken)
    {
        var work = await _work.FindAsync(run.ItemId, cancellationToken);
        var source = work is null ? null : await _sources.FindByIdAsync(work.SourceId, cancellationToken);
        var moved = await FindMoveAsync(run.SourceSystem, cancellationToken);
        var groups = new Dictionary<(string Kind, string Explanation, string UserId), long>();

        await foreach (var batch in _ledger.ReadAsync(new ImportLedgerQuery { RunId = run.ItemId, Outcome = ImportOutcome.Conflict, ReasonCode = MoodleComparisonReasons.Accepted }, cancellationToken).Chunk(BatchSize).WithCancellation(cancellationToken))
        {
            var acceptances = await FindAcceptancesAsync(run, batch, cancellationToken);

            foreach (var entry in batch)
            {
                var acceptance = acceptances.GetValueOrDefault(entry.ItemId);
                var key = (entry.SourceKind, acceptance?.Explanation, acceptance?.UserId);

                groups[key] = groups.GetValueOrDefault(key) + 1;
            }
        }

        return new MoodleSignOff
        {
            RunId = run.ItemId,
            MoveRunId = moved?.ItemId,
            MovedUtc = moved?.EndedUtc,
            ComparedUtc = run.EndedUtc,
            WwwRoot = source?.WwwRoot,
            Release = source?.Release,
            Backups = [.. (source?.Files ?? []).Select(file => new MoodleSignedBackup(file.Course?.FullName, file.Course?.TakenUtc, file.Hash)).OrderBy(backup => backup.Course, StringComparer.CurrentCultureIgnoreCase)],
            Counts = [.. MoodleComparisonCounts.Of(run.Totals, [.. work?.Stages.Select(stage => stage.Kind) ?? []])],
            Accepted = [.. groups.OrderByDescending(group => group.Value).Select(group => new MoodleAcceptedGroup(group.Key.Kind, group.Key.Explanation, group.Key.UserId, group.Value))],
        };
    }

    private Task<ImportRun> FindMoveAsync(string sourceSystem, CancellationToken cancellationToken)
        => FindAsync(MoodleConstants.Importer, run => run is { IsDryRun: false } && run.SourceSystem == sourceSystem, cancellationToken);

    private async Task<ImportRun> FindAsync(string importer, Func<ImportRun, bool> which, CancellationToken cancellationToken)
    {
        for (var skip = 0; ; skip += PageSize)
        {
            var (_, runs) = await _runs.PageByImporterAsync(importer, skip, PageSize, cancellationToken);

            if (runs.FirstOrDefault(which) is { } found)
            {
                return found;
            }

            if (runs.Count < PageSize)
            {
                return null;
            }
        }
    }

    private async Task<List<ExternalRecordKey>> ListOpenAsync(ImportRun run, ImportLedgerQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var keys = new List<ExternalRecordKey>();

        await foreach (var entry in _ledger.ReadAsync(
            new ImportLedgerQuery
            {
                RunId = run.ItemId,
                SourceKind = query.SourceKind,
                GroupId = query.GroupId,
                ReasonCodes = MoodleComparisonReasons.Open,
                Outcome = ImportOutcome.Conflict,
            },
            cancellationToken))
        {
            keys.Add(entry.GetKey());
        }

        return keys;
    }

    private async Task<int> ChangeEntriesAsync(
        ImportRun run,
        IReadOnlyCollection<ExternalRecordKey> records,
        Func<ImportLedgerEntry, bool> which,
        Func<ImportLedgerEntry, MoodleAcceptance, Task<ImportReason>> change,
        CancellationToken cancellationToken)
    {
        var changed = 0;
        var siteKey = GetSiteKey(run);

        foreach (var batch in records.Distinct().Chunk(BatchSize))
        {
            // An outcome of a run that brought the record is no finding of this comparison.
            var entries = (await _ledger.FindAsync(batch, run, cancellationToken)).Values
                .Where(entry => entry.RunId == run.ItemId && entry.Outcome == ImportOutcome.Conflict && which(entry))
                .ToList();
            var known = await ReadAcceptancesAsync(entries.Select(entry => MoodleAcceptance.GetRecordKey(siteKey, entry.SourceKind, entry.SourceId)), cancellationToken);
            var results = new List<ImportLedgerResult>();

            foreach (var entry in entries)
            {
                results.Add(new ImportLedgerResult
                {
                    Key = entry.GetKey(),
                    Outcome = entry.Outcome,
                    Reason = await change(entry, known.GetValueOrDefault(MoodleAcceptance.GetRecordKey(siteKey, entry.SourceKind, entry.SourceId))),
                });
            }

            await _ledger.RecordAsync(run, results, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
            changed += results.Count;
        }

        return changed;
    }

    // Nothing changes while a comparison is still at work or after it was signed.
    private async Task<int?> ChangeAsync(ImportRun run, Func<Task<int>> change, CancellationToken cancellationToken)
    {
        int? changed = null;

        await LockedAsync(
            run,
            async () =>
            {
                if (run is not { Importer: MoodleConstants.ComparisonImporter, Status: ImportRunStatus.Completed }
                    || (await _reviews.FindAsync(GetSiteKey(run), cancellationToken))?.FindSignOff(run.ItemId) is not null)
                {
                    return;
                }

                changed = await change();

                // The session let go of the run when it saved the batches, and would store it as a second one.
                if (changed > 0 && await _runs.FindByIdAsync(run.ItemId, cancellationToken) is { } saved)
                {
                    run.Totals = saved.Totals = [.. await _ledger.GetTotalsAsync(run.ItemId, cancellationToken)];
                    await _runs.UpdateAsync(saved, cancellationToken);
                    await _session.SaveChangesAsync(cancellationToken);
                }
            });

        return changed;
    }

    private async Task LockedAsync(ImportRun run, Func<Task> action)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(LockName + GetSiteKey(run), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return;
        }

        await using (locker)
        {
            await action();
        }
    }

    private async Task<Dictionary<string, MoodleAcceptance>> ReadAcceptancesAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, MoodleAcceptance>(StringComparer.Ordinal);

        foreach (var batch in keys.Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            foreach (var acceptance in await _session.Query<MoodleAcceptance, MoodleAcceptanceIndex>(index => index.RecordKey.IsIn(batch), collection: MoodleConstants.MoveCollectionName).ListAsync(cancellationToken))
            {
                found[MoodleAcceptance.GetRecordKey(acceptance.SiteKey, acceptance.SourceKind, acceptance.SourceId)] = acceptance;
            }
        }

        return found;
    }
}
