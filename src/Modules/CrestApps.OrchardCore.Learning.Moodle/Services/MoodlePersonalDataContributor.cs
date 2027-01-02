using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Exports what the reports of a move from Moodle say about a person, and empties it on request. Uploaded course
/// backups can't be changed: when one of the person's Moodle site is still here, the result says to delete it.
/// </summary>
internal sealed class MoodlePersonalDataContributor : IPersonalDataContributor
{
    private const string RecordKind = "MoodleMoveRecord";
    private const string AcceptanceKind = "MoodleMoveAcceptedDifference";

    private readonly IImportLedger _ledger;
    private readonly IMoodleComparisonService _comparisons;
    private readonly IMoodleSourceStore _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePersonalDataContributor"/> class.
    /// </summary>
    /// <param name="ledger">What became of each record of Moodle.</param>
    /// <param name="comparisons">The differences that were accepted.</param>
    /// <param name="sources">The uploaded backups.</param>
    public MoodlePersonalDataContributor(
        IImportLedger ledger,
        IMoodleComparisonService comparisons,
        IMoodleSourceStore sources)
    {
        _ledger = ledger;
        _comparisons = comparisons;
        _sources = sources;
    }

    /// <inheritdoc />
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var (system, personId) in await FindPeopleAsync(context.Subject, cancellationToken))
        {
            foreach (var entry in await _ledger.FindByPersonAsync(system, personId, cancellationToken))
            {
                var record = context.Add(RecordKind, entry.ItemId, entry.Label, entry.CreatedUtc);

                record.Fields["System"] = entry.SourceSystem;
                record.Fields["Kind"] = entry.SourceKind;
                record.Fields["SourceId"] = entry.SourceId;
                record.Fields["Outcome"] = entry.Outcome.ToString();
                record.Fields["Values"] = entry.Reason is { Values.Length: > 0 } reason ? string.Join("; ", reason.Values) : null;
            }
        }
    }

    /// <inheritdoc />
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var people = await FindPeopleAsync(context.Subject, cancellationToken);

        foreach (var (system, personId) in people)
        {
            var entries = await _ledger.ForgetPersonAsync(system, personId, cancellationToken);

            Count(context.Result, RecordKind, entries.Count);
            Count(context.Result, AcceptanceKind, await _comparisons.ForgetAsync(entries, cancellationToken));
        }

        var systems = people.Select(person => person.System).ToHashSet(StringComparer.Ordinal);

        if (systems.Count > 0 && (await _sources.GetAllAsync(cancellationToken)).Any(source => (source.Files.Count > 0 || source.Packages.Count > 0) && systems.Contains(source.GetSourceSystem())))
        {
            context.Result.Warnings.Add("Course backups of the person's Moodle site are still on this site and may hold their data. Delete them under Learning > Move from Moodle; a run that reads them again would bring the person back.");
        }
    }

    private static void Count(PersonalDataAnonymizeResult result, string kind, int count)
    {
        if (count > 0)
        {
            result.Count(kind, count);
        }
    }

    // A person may have had accounts on several Moodle sites, and several on one.
    private async Task<IReadOnlyList<(string System, string PersonId)>> FindPeopleAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var people = new List<(string, string)>();

        foreach (var userId in subject.UserIds)
        {
            people.AddRange((await _ledger.FindByTargetAsync(new RecordRef(MoodleTargetKinds.User, userId), cancellationToken))
                .Where(entry => entry.SourceKind == MoodleTables.Users && entry.SourceSystem.StartsWith(MoodleConstants.Importer + "/", StringComparison.Ordinal))
                .Select(entry => (entry.SourceSystem, entry.SourceId)));
        }

        return [.. people.Distinct()];
    }
}
