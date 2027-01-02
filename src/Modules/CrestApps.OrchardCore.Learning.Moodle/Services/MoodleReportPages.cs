using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Gathers what the report of a run and the list of its records show.
/// </summary>
public sealed class MoodleReportPages
{
    private readonly IImportRunStore _runs;
    private readonly IImportLedger _ledger;
    private readonly IImportLedgerExporter _exporter;
    private readonly IMoodleRunStore _work;
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleReviewService _reviews;
    private readonly MoodleReportBuilder _builder;
    private readonly MoodleReportText _reportText;
    private readonly MoodleLedgerText _text;
    private readonly LearnerUserLookup _users;
    private readonly IEnumerable<IMoodlePlanCheck> _plans;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReportPages"/> class.
    /// </summary>
    /// <param name="runs">The runs in the ledger.</param>
    /// <param name="ledger">The ledger.</param>
    /// <param name="exporter">Writes the records to files.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="reviews">What people marked as done.</param>
    /// <param name="builder">Makes the report.</param>
    /// <param name="reportText">The sentences about many records.</param>
    /// <param name="text">The sentences about one record.</param>
    /// <param name="users">The names of people.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleReportPages(
        IImportRunStore runs,
        IImportLedger ledger,
        IImportLedgerExporter exporter,
        IMoodleRunStore work,
        IMoodleSourceStore sources,
        IMoodleReviewService reviews,
        MoodleReportBuilder builder,
        MoodleReportText reportText,
        MoodleLedgerText text,
        LearnerUserLookup users,
        IEnumerable<IMoodlePlanCheck> plans,
        IStringLocalizer<MoodleReportPages> stringLocalizer)
    {
        _runs = runs;
        _ledger = ledger;
        _exporter = exporter;
        _work = work;
        _sources = sources;
        _reviews = reviews;
        _builder = builder;
        _reportText = reportText;
        _text = text;
        _users = users;
        _plans = plans;
        S = stringLocalizer;
    }

    /// <summary>
    /// Finds a run of a move from Moodle.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or <see langword="null"/>.</returns>
    public async Task<ImportRun> FindRunAsync(string runId, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(runId) && await _runs.FindByIdAsync(runId, cancellationToken) is { Importer: MoodleConstants.Importer } run ? run : null;

    /// <summary>
    /// Gathers the report of a run.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The model, or <see langword="null"/> when there is no such run.</returns>
    public async Task<MoodleReportViewModel> BuildReportAsync(string runId, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(runId, cancellationToken) is not { } run || await _work.FindAsync(runId, cancellationToken) is not { } work)
        {
            return null;
        }

        var source = await _sources.FindByIdAsync(work.SourceId, cancellationToken);
        var totals = run.Totals.Count > 0 ? run.Totals : [.. await _ledger.GetTotalsAsync(runId, cancellationToken)];
        var review = run.IsDryRun || GetSiteKey(run) is not { } siteKey ? null : await _reviews.FindAsync(siteKey, cancellationToken);
        var report = _builder.Build([.. totals], run.Groups, [.. work.Stages.Select(stage => stage.Kind)], review);
        var (listed, _) = await _ledger.PageAsync(new ImportLedgerQuery { RunId = runId }, 0, 1, cancellationToken);

        return new MoodleReportViewModel
        {
            Run = run,
            Source = source,
            Report = report,
            HasRecords = listed == totals.Sum(total => total.Count),
            CourseItems = await FindCourseItemsAsync(run, cancellationToken),
            UserNames = (await _users.GetUserNamesAsync(report.Todos.SelectMany(group => group.Items).Select(item => item.Mark?.UserId).Where(id => id is not null).Distinct(StringComparer.Ordinal))).AsReadOnly(),
            Extensions = _exporter.Extensions,
            PlanRooms = run.IsDryRun && _plans.FirstOrDefault() is { } plan ? await plan.CompareAsync(work, cancellationToken) : [],
        };
    }

    /// <summary>
    /// Keeps whether something is done.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="key">What it is.</param>
    /// <param name="isDone">Whether it is done.</param>
    /// <param name="userId">Who says so.</param>
    /// <param name="utcNow">The time.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the run has no such thing to finish, or the change could not be saved.</returns>
    public async Task<bool> MarkAsync(ImportRun run, string key, bool isDone, string userId, DateTime utcNow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.IsDryRun || GetSiteKey(run) is not { } siteKey)
        {
            return false;
        }

        var totals = run.Totals.Count > 0 ? run.Totals : [.. await _ledger.GetTotalsAsync(run.ItemId, cancellationToken)];
        var todo = _builder.Build([.. totals], run.Groups, []).Todos.SelectMany(group => group.Items).FirstOrDefault(item => item.Key == key);

        if (todo is null)
        {
            return false;
        }

        return await _reviews.ChangeAsync(
            siteKey,
            review =>
            {
                if (isDone)
                {
                    review.Marks[key] = new MoodleReviewMark { Count = todo.Count, UserId = userId, DoneUtc = utcNow };
                }
                else
                {
                    review.Marks.Remove(key);
                }
            },
            cancellationToken) is not null;
    }

    /// <summary>
    /// Fills the list of records.
    /// </summary>
    /// <param name="model">The model with the run and the filters.</param>
    /// <param name="skip">How many records come before the page.</param>
    /// <param name="take">How many records the page has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many records match.</returns>
    public async Task<int> FillRecordsAsync(MoodleRecordsViewModel model, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        var run = model.Run;
        var work = await _work.FindAsync(run.ItemId, cancellationToken);
        var (count, entries) = await _ledger.PageAsync(CreateQuery(model), skip, take, cancellationToken);

        model.List = new()
        {
            Source =
            [
                .. entries.Select(entry => new MoodleRecordRow
                {
                    Entry = entry,
                    KindTitle = _reportText.DescribeKind(entry.SourceKind),
                    OutcomeTitle = ImportOutcomeText.Describe(entry.Outcome, S),
                    CourseTitle = entry.GroupId is not null && run.Groups.TryGetValue(entry.GroupId, out var course) ? course : null,
                    Reason = entry.Reason is null ? null : _text.DescribeReason(entry.Reason)?.Value ?? entry.Reason.Code,
                }),
            ],
        };
        model.Extensions = _exporter.Extensions;
        model.ReasonText = string.IsNullOrEmpty(model.Reason) ? null : _reportText.DescribeReason(model.Kind, model.Reason);
        model.Kinds = [new SelectListItem(S["All kinds"], string.Empty), .. (work?.Stages ?? []).Select(stage => new SelectListItem(_reportText.DescribeKind(stage.Kind), stage.Kind, stage.Kind == model.Kind))];
        model.Outcomes = [new SelectListItem(S["Any outcome"], string.Empty), .. Enum.GetValues<ImportOutcome>().Select(outcome => new SelectListItem(ImportOutcomeText.Describe(outcome, S), outcome.ToString(), outcome == model.Outcome))];
        model.Courses = [new SelectListItem(S["All courses"], string.Empty), .. run.Groups.OrderBy(group => group.Value, StringComparer.CurrentCultureIgnoreCase).Select(group => new SelectListItem(group.Value, group.Key, group.Key == model.Course))];

        return count;
    }

    /// <summary>
    /// Writes the records that match the filters to a file that is deleted once it was read.
    /// </summary>
    /// <param name="model">The model with the run and the filters.</param>
    /// <param name="extension">The ending of the file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/> when nothing writes such files.</returns>
    public async Task<Stream> WriteRecordsAsync(MoodleRecordsViewModel model, string extension, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!_exporter.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        // A run of a large site has more records than fit in the memory.
        var file = new FileStream(
            Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);

        try
        {
            await _exporter.WriteAsync(model.Run, CreateQuery(model), extension, file, cancellationToken);
            file.Position = 0;

            return file;
        }
        catch
        {
            await file.DisposeAsync();

            throw;
        }
    }

    private static ImportLedgerQuery CreateQuery(MoodleRecordsViewModel model)
        => new()
        {
            RunId = model.Run.ItemId,
            SourceKind = model.Kind,
            Outcome = model.Outcome,
            ReasonCode = model.Reason,
            GroupId = model.Course,
        };

    private static string GetSiteKey(ImportRun run)
        => run.SourceSystem?.StartsWith(MoodleConstants.Importer + "/", StringComparison.Ordinal) == true ? run.SourceSystem[(MoodleConstants.Importer.Length + 1)..] : null;

    private async Task<Dictionary<string, string>> FindCourseItemsAsync(ImportRun run, CancellationToken cancellationToken)
        => (await _ledger.FindAsync([.. run.Groups.Keys.Select(id => new ExternalRecordKey(run.SourceSystem, MoodleTables.Courses, id))], run, cancellationToken))
            .Where(pair => pair.Value.Target.Kind == RecordKinds.ContentItem && !string.IsNullOrEmpty(pair.Value.Target.Id))
            .ToDictionary(pair => pair.Key.Id, pair => pair.Value.Target.Id, StringComparer.Ordinal);
}
