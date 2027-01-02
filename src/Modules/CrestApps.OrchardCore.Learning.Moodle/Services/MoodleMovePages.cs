using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Gathers what the pages of a move and of a run show.
/// </summary>
public sealed class MoodleMovePages
{
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleMappingService _mappings;
    private readonly IImportRunStore _runs;
    private readonly IMoodleRunStore _work;
    private readonly IImportLedger _ledger;
    private readonly LearnerUserLookup _users;
    private readonly MoodleLedgerText _text;
    private readonly IMoodleRunService _service;
    private readonly IMoodleComparisonService _comparisons;
    private readonly MoodleComparisonPages _comparisonPages;
    private readonly IEnumerable<IMoodlePlanCheck> _plans;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMovePages"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="mappings">The answers.</param>
    /// <param name="runs">The runs in the ledger.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="ledger">The ledger.</param>
    /// <param name="users">The names of people.</param>
    /// <param name="text">Names the kinds of records.</param>
    /// <param name="service">Finds the run that is open, and the last one.</param>
    /// <param name="comparisons">Finds the last comparison.</param>
    /// <param name="comparisonPages">Says what it found.</param>
    public MoodleMovePages(
        IMoodleSourceStore sources,
        IMoodleMappingService mappings,
        IImportRunStore runs,
        IMoodleRunStore work,
        IImportLedger ledger,
        LearnerUserLookup users,
        MoodleLedgerText text,
        IMoodleRunService service,
        IMoodleComparisonService comparisons,
        MoodleComparisonPages comparisonPages,
        IEnumerable<IMoodlePlanCheck> plans)
    {
        _sources = sources;
        _mappings = mappings;
        _runs = runs;
        _work = work;
        _ledger = ledger;
        _users = users;
        _text = text;
        _service = service;
        _comparisons = comparisons;
        _comparisonPages = comparisonPages;
        _plans = plans;
    }

    /// <summary>
    /// Gathers the page of a move.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="maximumRuns">How many runs are listed.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model, without its upload form.</returns>
    public async Task<MoodleMoveViewModel> BuildMoveAsync(MoodleSource source, int maximumRuns, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);

        var open = await _service.FindOpenAsync(cancellationToken);
        var compared = source.SiteKey is null ? null : await _comparisons.FindLastAsync(source.GetSourceSystem(), cancellationToken);
        var isInUse = open is not null && (await _work.FindAsync(open.ItemId, cancellationToken))?.SourceId == source.ItemId;
        var (_, all) = await _runs.PageByImporterAsync(MoodleConstants.Importer, 0, maximumRuns, cancellationToken);
        var runs = all.Where(run => run.SourceSystem == source.GetSourceSystem()).ToList();
        var names = await _users.GetUserNamesAsync(runs.Append(open).Where(run => run is not null).Select(run => run.UserId));

        return new MoodleMoveViewModel
        {
            Source = source,
            Mapping = source.SiteKey is null ? null : await _mappings.GetLatestAsync(source.SiteKey, cancellationToken),
            OpenRun = open is null ? null : ToRow(open, names),
            IsInUse = isInUse,
            CanCompare = source.SiteKey is not null && await _service.FindLastMoveAsync(source.GetSourceSystem(), cancellationToken) is not null,
            Comparison = compared is null ? null : await _comparisonPages.BuildAsync(compared, cancellationToken),
            DryRunOverPlan = await FindDryRunOverPlanAsync(runs, cancellationToken),
            Files = new AdminListContext<MoodleFileRow>
            {
                Source = [.. source.Files.OrderBy(file => file.Course.FullName, StringComparer.CurrentCultureIgnoreCase).Select(file => new MoodleFileRow { SourceId = source.ItemId, File = file, CanRemove = !isInUse })],
            },
            Runs = new AdminListContext<MoodleRunRow> { Source = [.. runs.Select(run => ToRow(run, names))] },
        };
    }

    /// <summary>
    /// Gathers the page of a run.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model, or <see langword="null"/> when there is no such run.</returns>
    public async Task<MoodleRunViewModel> BuildRunAsync(string runId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(runId)
            || await _runs.FindByIdAsync(runId, cancellationToken) is not { Importer: MoodleConstants.Importer or MoodleConstants.ComparisonImporter } run
            || await _work.FindAsync(runId, cancellationToken) is not { } work)
        {
            return null;
        }

        // The totals of a run are kept once it ends. Before that, and for a run that stopped, they are counted now.
        var totals = run.Totals.Count > 0 ? run.Totals : [.. await _ledger.GetTotalsAsync(runId, cancellationToken)];
        var newest = (await _runs.PageByImporterAsync(MoodleConstants.Importer, 0, 1, cancellationToken)).Items is [var last, ..] ? last : null;

        return new MoodleRunViewModel
        {
            Run = run,
            Work = work,
            Source = await _sources.FindByIdAsync(work.SourceId, cancellationToken),
            StartedBy = (await _users.GetUserNamesAsync([run.UserId])).TryGetValue(run.UserId ?? string.Empty, out var name) ? name : null,
            StatusReason = run.StatusReason is null ? null : _text.DescribeReason(run.StatusReason)?.Value ?? run.StatusReason.Code,
            CanRepeat = !work.IsComparison && newest?.ItemId == runId && run.Status is ImportRunStatus.Paused or ImportRunStatus.Stopped or ImportRunStatus.Completed,
            Stages = [.. work.Stages.Select(stage => ToStage(stage, [.. totals.Where(total => total.SourceKind == stage.Kind)]))],
        };
    }

    // The last run, when it is a dry run that found more than the plan of this site allows now.
    private async Task<string> FindDryRunOverPlanAsync(IReadOnlyList<ImportRun> runs, CancellationToken cancellationToken)
        => runs is [{ IsDryRun: true, Status: ImportRunStatus.Completed } last, ..] &&
            _plans.FirstOrDefault() is { } plan &&
            await _work.FindAsync(last.ItemId, cancellationToken) is { } work &&
            (await plan.CompareAsync(work, cancellationToken)).Any(room => !room.Fits)
                ? last.ItemId
                : null;

    private static MoodleRunRow ToRow(ImportRun run, IDictionary<string, string> names)
        => new() { Run = run, StartedBy = names.TryGetValue(run.UserId ?? string.Empty, out var name) ? name : null };

    private MoodleRunStageViewModel ToStage(MoodleRunStage stage, IReadOnlyList<ImportLedgerTotal> totals)
        => new()
        {
            Stage = stage,
            Title = _text.DescribeKind(stage.Kind)?.Value ?? stage.Kind,
            Carried = totals.Where(total => total.Outcome is ImportOutcome.Created or ImportOutcome.Matched or ImportOutcome.Updated or ImportOutcome.Unchanged).Sum(total => total.Count),
            LeftOut = totals.Where(total => total.Outcome == ImportOutcome.NotCarried).Sum(total => total.Count),
            Conflicts = totals.Where(total => total.Outcome == ImportOutcome.Conflict).Sum(total => total.Count),
            Failed = totals.Where(total => total.Outcome == ImportOutcome.Failed).Sum(total => total.Count),
        };
}
