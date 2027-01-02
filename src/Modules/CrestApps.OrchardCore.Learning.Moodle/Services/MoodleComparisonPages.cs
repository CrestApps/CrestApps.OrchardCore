using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Fills the pages of a comparison with Moodle.
/// </summary>
public sealed class MoodleComparisonPages
{
    private const int SampleCount = 10;

    private readonly IImportRunStore _runs;
    private readonly IImportLedger _ledger;
    private readonly IMoodleRunStore _work;
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleReviewService _reviews;
    private readonly IMoodleComparisonService _comparisons;
    private readonly MoodleComparisonText _text;
    private readonly LearnerUserLookup _users;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleComparisonPages"/> class.
    /// </summary>
    /// <param name="runs">The comparisons.</param>
    /// <param name="ledger">What they found.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="reviews">The signatures.</param>
    /// <param name="comparisons">Accepts differences and signs comparisons off.</param>
    /// <param name="text">Says what was found.</param>
    /// <param name="users">The names of users.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleComparisonPages(
        IImportRunStore runs,
        IImportLedger ledger,
        IMoodleRunStore work,
        IMoodleSourceStore sources,
        IMoodleReviewService reviews,
        IMoodleComparisonService comparisons,
        MoodleComparisonText text,
        LearnerUserLookup users,
        IStringLocalizer<MoodleComparisonPages> stringLocalizer)
    {
        _runs = runs;
        _ledger = ledger;
        _work = work;
        _sources = sources;
        _reviews = reviews;
        _comparisons = comparisons;
        _text = text;
        _users = users;
        S = stringLocalizer;
    }

    /// <summary>
    /// Finds a comparison.
    /// </summary>
    /// <param name="runId">Its id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The comparison, or <see langword="null"/>.</returns>
    public async Task<ImportRun> FindRunAsync(string runId, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(runId) && await _runs.FindByIdAsync(runId, cancellationToken) is { Importer: MoodleConstants.ComparisonImporter } run ? run : null;

    /// <summary>
    /// Builds what a comparison found.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model.</returns>
    public async Task<MoodleComparisonViewModel> BuildAsync(ImportRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        var work = await _work.FindAsync(run.ItemId, cancellationToken);
        var counts = MoodleComparisonCounts.Of(run.Totals, [.. work?.Stages.Select(stage => stage.Kind) ?? []]);
        var error = await _comparisons.FindSignOffErrorAsync(run, cancellationToken);

        return new MoodleComparisonViewModel
        {
            Run = run,
            Source = work is null ? null : await _sources.FindByIdAsync(work.SourceId, cancellationToken),
            StartedBy = (await _users.GetUserNamesAsync([run.UserId])).TryGetValue(run.UserId ?? string.Empty, out var name) ? name : null,
            Counts = counts,
            Titles = GetTitles(counts),
            SignOff = await FindSignOffAsync(run, cancellationToken),
            SignOffError = error,
            SignOffErrorText = error is null ? null : _text.DescribeSignOffError(error).Value,
        };
    }

    /// <summary>
    /// Fills the list of differences.
    /// </summary>
    /// <param name="model">The model, with the comparison and the filters.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to show.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task FillDifferencesAsync(MoodleDifferencesViewModel model, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        var run = model.Run;
        var (count, entries) = await _ledger.PageAsync(CreateQuery(model), skip, take, cancellationToken);
        var acceptances = await _comparisons.FindAcceptancesAsync(run, entries, cancellationToken);
        var names = await _users.GetUserNamesAsync(acceptances.Values.Select(acceptance => acceptance.UserId).Distinct(StringComparer.Ordinal));
        var work = await _work.FindAsync(run.ItemId, cancellationToken);
        var kinds = MoodleComparisonCounts.Of(run.Totals, [.. work?.Stages.Select(stage => stage.Kind) ?? []]);

        model.Count = count;
        model.CanChange = model.State != MoodleDifferenceState.Failed && run.Status == ImportRunStatus.Completed && await FindSignOffAsync(run, cancellationToken) is null;
        model.List = new()
        {
            Source =
            [
                .. entries.Select(entry =>
                {
                    var values = _text.Read(entry.Reason).Where(value => !value.IsSame).ToList();
                    var acceptance = acceptances.GetValueOrDefault(entry.ItemId);

                    return new MoodleDifferenceRow
                    {
                        Entry = entry,
                        KindTitle = GetKindTitle(entry.SourceKind),
                        CourseTitle = GetCourseTitle(run, entry),
                        Values = values,
                        Reason = values.Count > 0 || entry.Reason is null ? null : _text.DescribeReason(entry.Reason)?.Value ?? entry.Reason.Code,
                        Acceptance = acceptance,
                        AcceptedBy = acceptance?.UserId is { } userId && names.TryGetValue(userId, out var name) ? name : null,
                        CanSelect = model.CanChange,
                    };
                }),
            ],
        };
        model.States =
        [
            new SelectListItem(S["Open"], nameof(MoodleDifferenceState.Open), model.State == MoodleDifferenceState.Open),
            new SelectListItem(S["Accepted"], nameof(MoodleDifferenceState.Accepted), model.State == MoodleDifferenceState.Accepted),
            new SelectListItem(S["Not compared"], nameof(MoodleDifferenceState.Failed), model.State == MoodleDifferenceState.Failed),
        ];
        model.Kinds = GetKindOptions(kinds.Where(counts => counts.Open + counts.Accepted > 0), model.Kind);
        model.Courses = [new SelectListItem(S["All courses"], string.Empty), .. run.Groups.OrderBy(group => group.Value, StringComparer.CurrentCultureIgnoreCase).Select(group => new SelectListItem(group.Value, group.Key, group.Key == model.Course))];
    }

    /// <summary>
    /// Builds the query of a list of differences.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <returns>The query.</returns>
    public static ImportLedgerQuery CreateQuery(MoodleDifferencesViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        return new ImportLedgerQuery
        {
            RunId = model.Run.ItemId,
            SourceKind = model.Kind,
            GroupId = model.Course,
            Outcome = model.State == MoodleDifferenceState.Failed ? ImportOutcome.Failed : ImportOutcome.Conflict,
            ReasonCodes = model.State switch
            {
                MoodleDifferenceState.Open => MoodleComparisonReasons.Open,
                MoodleDifferenceState.Accepted => [MoodleComparisonReasons.Accepted],
                _ => [],
            },
        };
    }

    /// <summary>
    /// Counts the open differences that match the filters of a list.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many there are.</returns>
    public async Task<int> CountAsync(MoodleDifferencesViewModel model, CancellationToken cancellationToken)
        => (await _ledger.PageAsync(CreateQuery(model), 0, 1, cancellationToken)).Count;

    /// <summary>
    /// Reads what the check boxes of a list posted.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="keys">The posted values.</param>
    /// <returns>The records. What is no record is left out.</returns>
    public static IReadOnlyList<ExternalRecordKey> ReadKeys(ImportRun run, IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(run);

        return
        [
            .. (keys ?? [])
                .Select(key => key?.Split('|', 2))
                .Where(parts => parts is [{ Length: > 0 and <= ExternalRecordKey.MaxKindLength }, { Length: > 0 and <= ExternalRecordKey.MaxIdLength }])
                .Select(parts => new ExternalRecordKey(run.SourceSystem, parts[0], parts[1]))
                .Distinct(),
        ];
    }

    /// <summary>
    /// Picks records at random, some of every kind.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="kind">The kind to pick from, or <see langword="null"/> for all of them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model.</returns>
    public async Task<MoodleSamplesViewModel> PickSamplesAsync(ImportRun run, string kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        var work = await _work.FindAsync(run.ItemId, cancellationToken);
        var source = work is null ? null : await _sources.FindByIdAsync(work.SourceId, cancellationToken);
        var counts = MoodleComparisonCounts.Of(run.Totals, [.. work?.Stages.Select(stage => stage.Kind) ?? []]).Where(counts => counts.Same > 0).ToList();
        var samples = new List<MoodleSampleViewModel>();

        foreach (var (sourceKind, position) in Draw(counts.Where(counts => string.IsNullOrEmpty(kind) || counts.Kind == kind)))
        {
            var (_, items) = await _ledger.PageAsync(new ImportLedgerQuery { RunId = run.ItemId, SourceKind = sourceKind, Outcome = ImportOutcome.Unchanged }, position, 1, cancellationToken);

            if (items is [var entry, ..])
            {
                samples.Add(new MoodleSampleViewModel
                {
                    Entry = entry,
                    KindTitle = GetKindTitle(sourceKind),
                    CourseTitle = GetCourseTitle(run, entry),
                    Values = _text.Read(entry.Reason),
                    MoodleUrl = GetMoodleUrl(source, entry),
                });
            }
        }

        return new MoodleSamplesViewModel
        {
            Run = run,
            Kind = kind,
            Samples = samples,
            Kinds = GetKindOptions(counts, kind),
        };
    }

    /// <summary>
    /// Builds the document of a comparison that was signed off.
    /// </summary>
    /// <param name="run">The comparison.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model, or <see langword="null"/> when nobody signed it.</returns>
    public async Task<MoodleDocumentViewModel> BuildDocumentAsync(ImportRun run, CancellationToken cancellationToken)
        => await FindSignOffAsync(run, cancellationToken) is not { } signOff
            ? null
            : new MoodleDocumentViewModel
            {
                Run = run,
                SignOff = signOff,
                Titles = GetTitles(signOff.Counts),
                UserNames = (await _users.GetUserNamesAsync(signOff.Accepted.Select(group => group.UserId).Append(signOff.UserId).Where(id => id is not null).Distinct(StringComparer.Ordinal))).AsReadOnly(),
            };

    // Each kind in turn gives one record until there are enough, so a site with a million completions shows a course too.
    private static List<(string Kind, int Position)> Draw(IEnumerable<MoodleComparisonCounts> counts)
    {
        var drawn = new HashSet<(string, int)>();
        var left = counts.ToDictionary(count => count.Kind, count => count.Same, StringComparer.Ordinal);

        while (drawn.Count < SampleCount && left.Count > 0)
        {
            foreach (var kind in left.Keys.ToList())
            {
                if (drawn.Count == SampleCount)
                {
                    break;
                }

                var total = (int)Math.Min(left[kind], int.MaxValue);
                var taken = drawn.Count(pick => pick.Item1 == kind);

                if (taken == total)
                {
                    left.Remove(kind);

                    continue;
                }

                var position = Random.Shared.Next(total);

                while (!drawn.Add((kind, position)))
                {
                    position = (position + 1) % total;
                }
            }
        }

        return [.. drawn.OrderBy(pick => pick.Item1, StringComparer.Ordinal)];
    }

    // Where a person finds the record in Moodle. Most records are on the page of their course.
    private static string GetMoodleUrl(MoodleSource source, ImportLedgerEntry entry)
    {
        if (!Uri.TryCreate(source?.WwwRoot, UriKind.Absolute, out var root) || root.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var path = entry.SourceKind switch
        {
            MoodleTables.Users => "/user/profile.php?id=" + Uri.EscapeDataString(entry.SourceId),
            MoodleTables.Courses => "/course/view.php?id=" + Uri.EscapeDataString(entry.SourceId),
            MoodleTables.Grades when entry.GroupId is not null => "/grade/report/grader/index.php?id=" + Uri.EscapeDataString(entry.GroupId),
            MoodleTables.CourseModuleCompletions or MoodleTables.CourseCompletions when entry.GroupId is not null => "/report/progress/index.php?course=" + Uri.EscapeDataString(entry.GroupId),
            MoodleTables.Enrolments when entry.GroupId is not null => "/user/index.php?id=" + Uri.EscapeDataString(entry.GroupId),
            MoodleTables.CourseModules or MoodleTables.Files when entry.GroupId is not null => "/course/view.php?id=" + Uri.EscapeDataString(entry.GroupId),
            _ => null,
        };

        return path is null ? null : root.AbsoluteUri.TrimEnd('/') + path;
    }

    private static string GetCourseTitle(ImportRun run, ImportLedgerEntry entry)
        => entry.GroupId is not null && run.Groups.TryGetValue(entry.GroupId, out var title) ? title : null;

    private async Task<MoodleSignOff> FindSignOffAsync(ImportRun run, CancellationToken cancellationToken)
        => (await _reviews.FindAsync(run.SourceSystem[(MoodleConstants.Importer.Length + 1)..], cancellationToken))?.FindSignOff(run.ItemId);

    private string GetKindTitle(string kind)
        => _text.DescribeKind(kind)?.Value ?? kind;

    private Dictionary<string, string> GetTitles(IEnumerable<MoodleComparisonCounts> counts)
        => counts.ToDictionary(count => count.Kind, count => GetKindTitle(count.Kind), StringComparer.Ordinal);

    private List<SelectListItem> GetKindOptions(IEnumerable<MoodleComparisonCounts> counts, string selected)
        => [new SelectListItem(S["All kinds"], string.Empty), .. counts.Select(count => new SelectListItem(GetKindTitle(count.Kind), count.Kind, count.Kind == selected))];
}
