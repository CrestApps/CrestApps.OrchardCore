using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// Shows what a comparison with Moodle found, accepts differences, and takes the signature.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodleComparisonsController : Controller
{
    private readonly MoodleComparisonPages _pages;
    private readonly IMoodleComparisonService _comparisons;
    private readonly MoodleComparisonText _text;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    private readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleComparisonsController"/> class.
    /// </summary>
    /// <param name="pages">Fills the pages.</param>
    /// <param name="comparisons">Accepts differences and signs comparisons off.</param>
    /// <param name="text">Says why something can't be done.</param>
    /// <param name="authorizationService">Checks the permission.</param>
    /// <param name="notifier">Tells what happened.</param>
    /// <param name="updateModelAccessor">Binds the editors.</param>
    /// <param name="htmlLocalizer">The localizer.</param>
    public MoodleComparisonsController(
        MoodleComparisonPages pages,
        IMoodleComparisonService comparisons,
        MoodleComparisonText text,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<MoodleComparisonsController> htmlLocalizer)
    {
        _pages = pages;
        _comparisons = comparisons;
        _text = text;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows what a comparison found.
    /// </summary>
    /// <param name="runId">The comparison.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/comparisons/{runId}", "LearningMoodleComparison")]
    public Task<IActionResult> Details(string runId)
        => WithRunAsync(runId, async run => View(await _pages.BuildAsync(run, HttpContext.RequestAborted)));

    /// <summary>
    /// Lists the differences.
    /// </summary>
    /// <param name="model">The comparison and the filters.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The size of a page.</param>
    /// <param name="shapeFactory">Makes the pager and the filters.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/comparisons/{runId}/differences", "LearningMoodleDifferences")]
    public Task<IActionResult> Differences(
        MoodleDifferencesViewModel model,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
        => WithRunAsync(model.RunId, async run =>
        {
            var pager = new Pager(pagerParameters, pagerOptions.Value);

            model.Run = run;
            await _pages.FillDifferencesAsync(model, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
            model.List.Pager = await shapeFactory.PagerAsync(pager, model.Count, ToRoute(model.State, model.Kind, model.Course));
            model.List.ToolbarActions = await shapeFactory.CreateAsync("MoodleDifferenceFilters", Arguments.From(new { ListModel = model }));

            return View(model);
        });

    /// <summary>
    /// Asks why the ticked differences, or all that match, are accepted.
    /// </summary>
    /// <param name="model">The comparison and the filters.</param>
    /// <param name="itemIds">The ticked differences.</param>
    /// <param name="all">Whether all that match are meant.</param>
    /// <param name="displayManager">Builds the form.</param>
    /// <returns>The page.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/comparisons/{runId}/differences/accept", "LearningMoodleDifferencesAccept")]
    public Task<IActionResult> Accept(
        MoodleDifferencesViewModel model,
        string[] itemIds,
        bool all,
        [FromServices] IDisplayManager<MoodleAcceptanceForm> displayManager)
        => WithRunAsync(model.RunId, async run =>
        {
            var form = await CreateFormAsync(model, run, itemIds, all);

            if (form.Count == 0)
            {
                await _notifier.WarningAsync(H["Tick the differences you want to accept first."]);

                return ToDifferences(model);
            }

            return View(new MoodleAcceptanceViewModel { Form = form, Editor = await displayManager.BuildEditorAsync(form, _updateModelAccessor.ModelUpdater, isNew: true) });
        });

    /// <summary>
    /// Accepts differences.
    /// </summary>
    /// <param name="model">The comparison and the filters.</param>
    /// <param name="itemIds">The ticked differences.</param>
    /// <param name="all">Whether all that match are meant.</param>
    /// <param name="displayManager">Reads the form.</param>
    /// <returns>The list, or the form again.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/comparisons/{runId}/differences/accept/save", "LearningMoodleDifferencesAcceptSave")]
    public Task<IActionResult> AcceptSave(
        MoodleDifferencesViewModel model,
        string[] itemIds,
        bool all,
        [FromServices] IDisplayManager<MoodleAcceptanceForm> displayManager)
        => WithRunAsync(model.RunId, async run =>
        {
            var form = await CreateFormAsync(model, run, itemIds, all);
            var editor = await displayManager.UpdateEditorAsync(form, _updateModelAccessor.ModelUpdater, isNew: true);

            if (!ModelState.IsValid)
            {
                return View(nameof(Accept), new MoodleAcceptanceViewModel { Form = form, Editor = editor });
            }

            var records = all ? null : MoodleComparisonPages.ReadKeys(run, form.Keys);
            var accepted = await _comparisons.AcceptAsync(run, records, new ImportLedgerQuery { SourceKind = model.Kind, GroupId = model.Course }, form.Explanation, GetUserId(), HttpContext.RequestAborted);

            await TellAsync(accepted, count => H.Plural(count, "One difference is accepted.", "{0} differences are accepted."));

            return ToDifferences(model);
        });

    /// <summary>
    /// Opens accepted differences again.
    /// </summary>
    /// <param name="model">The comparison and the filters.</param>
    /// <param name="itemIds">The ticked differences.</param>
    /// <returns>The list.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/comparisons/{runId}/differences/withdraw", "LearningMoodleDifferencesWithdraw")]
    public Task<IActionResult> Withdraw(MoodleDifferencesViewModel model, string[] itemIds)
        => WithRunAsync(model.RunId, async run =>
        {
            var records = MoodleComparisonPages.ReadKeys(run, itemIds);

            if (records.Count == 0)
            {
                await _notifier.WarningAsync(H["Tick the differences you want to open again first."]);

                return ToDifferences(model);
            }

            await TellAsync(await _comparisons.WithdrawAsync(run, records, HttpContext.RequestAborted), count => H.Plural(count, "One difference is open again.", "{0} differences are open again."));

            return ToDifferences(model);
        });

    /// <summary>
    /// Shows records picked at random, as Moodle and the site have them.
    /// </summary>
    /// <param name="runId">The comparison.</param>
    /// <param name="kind">The kind of record to pick from.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/comparisons/{runId}/samples", "LearningMoodleSamples")]
    public Task<IActionResult> Samples(string runId, string kind)
        => WithRunAsync(runId, async run => View(await _pages.PickSamplesAsync(run, kind, HttpContext.RequestAborted)));

    /// <summary>
    /// Asks for the signature.
    /// </summary>
    /// <param name="runId">The comparison.</param>
    /// <param name="displayManager">Builds the form.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/comparisons/{runId}/sign", "LearningMoodleSignOff")]
    public Task<IActionResult> Sign(string runId, [FromServices] IDisplayManager<MoodleSignOffForm> displayManager)
        => WithRunAsync(runId, async run =>
        {
            var form = new MoodleSignOffForm { Comparison = await _pages.BuildAsync(run, HttpContext.RequestAborted) };

            return form.Comparison.SignOffError is { } error
                ? await RefuseAsync(runId, error)
                : View(new MoodleSignOffViewModel { Form = form, Editor = await displayManager.BuildEditorAsync(form, _updateModelAccessor.ModelUpdater, isNew: true) });
        });

    /// <summary>
    /// Signs the comparison off.
    /// </summary>
    /// <param name="runId">The comparison.</param>
    /// <param name="displayManager">Reads the form.</param>
    /// <returns>The document, or the form again.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Sign))]
    [Admin("learning/moodle/comparisons/{runId}/sign", "LearningMoodleSignOff")]
    public Task<IActionResult> SignPost(string runId, [FromServices] IDisplayManager<MoodleSignOffForm> displayManager)
        => WithRunAsync(runId, async run =>
        {
            var form = new MoodleSignOffForm { Comparison = await _pages.BuildAsync(run, HttpContext.RequestAborted) };
            var editor = await displayManager.UpdateEditorAsync(form, _updateModelAccessor.ModelUpdater, isNew: true);

            if (!ModelState.IsValid)
            {
                return View(nameof(Sign), new MoodleSignOffViewModel { Form = form, Editor = editor });
            }

            if (await _comparisons.SignOffAsync(run, form.Name, form.Note, GetUserId(), HttpContext.RequestAborted) is { } error)
            {
                return await RefuseAsync(runId, error);
            }

            await _notifier.SuccessAsync(H["The comparison is signed off."]);

            return RedirectToAction(nameof(Document), new { runId });
        });

    /// <summary>
    /// Shows the document of a comparison that was signed off.
    /// </summary>
    /// <param name="runId">The comparison.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/comparisons/{runId}/document", "LearningMoodleSignOffDocument")]
    public Task<IActionResult> Document(string runId)
        => WithRunAsync(runId, async run => await _pages.BuildDocumentAsync(run, HttpContext.RequestAborted) is { } model ? View(model) : NotFound());

    private static RouteValueDictionary ToRoute(MoodleDifferenceState state, string kind, string course)
        => new()
        {
            ["state"] = state,
            ["kind"] = kind,
            ["course"] = course,
        };

    private RedirectToActionResult ToDifferences(MoodleDifferencesViewModel model)
    {
        var route = ToRoute(model.State, model.Kind, model.Course);

        route["runId"] = model.RunId;

        return RedirectToAction(nameof(Differences), route);
    }

    private async Task<MoodleAcceptanceForm> CreateFormAsync(MoodleDifferencesViewModel model, ImportRun run, string[] itemIds, bool all)
    {
        model.Run = run;
        model.State = MoodleDifferenceState.Open;

        return new MoodleAcceptanceForm
        {
            Run = run,
            Kind = model.Kind,
            Course = model.Course,
            Keys = all ? [] : itemIds,
            Count = all ? await _pages.CountAsync(model, HttpContext.RequestAborted) : MoodleComparisonPages.ReadKeys(run, itemIds).Count,
        };
    }

    private ValueTask TellAsync(int? count, Func<int, LocalizedHtmlString> done)
        => count switch
        {
            null => _notifier.ErrorAsync(H["The comparison can't be changed. It is signed off, or somebody else changes it at the moment."]),
            0 => _notifier.WarningAsync(H["Nothing changed. Somebody else may have been faster."]),
            var changed => _notifier.SuccessAsync(done(changed.Value)),
        };

    private async Task<IActionResult> RefuseAsync(string runId, string error)
    {
        await _notifier.ErrorAsync(H["{0}", _text.DescribeSignOffError(error).Value]);

        return RedirectToAction(nameof(Details), new { runId });
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    // A comparison that is still at work has the page every run has.
    private async Task<IActionResult> WithRunAsync(string runId, Func<ImportRun, Task<IActionResult>> show)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle))
        {
            return Forbid();
        }

        if (await _pages.FindRunAsync(runId, HttpContext.RequestAborted) is not { } run)
        {
            return NotFound();
        }

        return run.Status == ImportRunStatus.Completed
            ? await show(run)
            : RedirectToAction("Details", "MoodleRuns", new { runId });
    }
}
