using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrchardCore.Admin;
using OrchardCore.BackgroundJobs;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// The runs of a move: starts them, shows how far they are and changes where they stand.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodleRunsController : Controller
{
    private readonly IMoodleRunService _service;
    private readonly MoodleMovePages _pages;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly MoodleLedgerText _text;

    private readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRunsController"/> class.
    /// </summary>
    /// <param name="service">Starts and changes runs.</param>
    /// <param name="pages">Gathers what the pages show.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="text">Says what went wrong.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public MoodleRunsController(
        IMoodleRunService service,
        MoodleMovePages pages,
        IAuthorizationService authorizationService,
        INotifier notifier,
        MoodleLedgerText text,
        IHtmlLocalizer<MoodleRunsController> htmlLocalizer)
    {
        _service = service;
        _pages = pages;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _text = text;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Starts a run.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <param name="isDryRun">Whether it only tells what a run would do.</param>
    /// <returns>A redirect to the run, to the questions when one has no answer, or back to the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/start", "LearningMoodleRunsStart")]
    public async Task<IActionResult> Start(string id, bool isDryRun)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await _service.StartAsync(id, isDryRun, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            GoOn();

            return RedirectToAction(nameof(Details), new { runId = result.Run.ItemId });
        }

        await _notifier.ErrorAsync(H["{0}", _text.DescribeRunError(result).Value]);

        return result.Error == MoodleRunErrors.Unanswered
            ? RedirectToAction("Edit", "MoodleQuestions", new { id })
            : RedirectToAction("Details", "MoodleMoves", new { id });
    }

    /// <summary>
    /// Starts a comparison of the site with Moodle.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <returns>The page of the comparison, or the page of the source when it was refused.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/compare", "LearningMoodleRunsCompare")]
    public async Task<IActionResult> Compare(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await _service.StartComparisonAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            GoOn();

            return RedirectToAction(nameof(Details), new { runId = result.Run.ItemId });
        }

        await _notifier.ErrorAsync(H["{0}", _text.DescribeRunError(result).Value]);

        return RedirectToAction("Details", "MoodleMoves", new { id });
    }

    /// <summary>
    /// Shows a run.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/runs/{runId}", "LearningMoodleRunsDetails")]
    public async Task<IActionResult> Details(string runId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _pages.BuildRunAsync(runId, HttpContext.RequestAborted) is not { } model)
        {
            return NotFound();
        }

        // What a comparison found has a page of its own.
        return model.Work.IsComparison && model.Run.Status == ImportRunStatus.Completed
            ? RedirectToAction("Details", "MoodleComparisons", new { runId })
            : View(model);
    }

    /// <summary>
    /// Gives the part of the page that says how far the run is.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>The part.</returns>
    [HttpGet]
    [Admin("learning/moodle/runs/{runId}/progress", "LearningMoodleRunsProgress")]
    public async Task<IActionResult> Progress(string runId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        Response.Headers.CacheControl = "no-store";

        return await _pages.BuildRunAsync(runId, HttpContext.RequestAborted) is { } model ? PartialView("_Progress", model) : NotFound();
    }

    /// <summary>
    /// Lets a run wait.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>A redirect to the run.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/runs/{runId}/pause", "LearningMoodleRunsPause")]
    public Task<IActionResult> Pause(string runId)
        => ChangeAsync(runId, () => _service.PauseAsync(runId, HttpContext.RequestAborted), H["The run is paused. What was carried so far stays."]);

    /// <summary>
    /// Goes on with a run that waits or stopped itself.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>A redirect to the run.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/runs/{runId}/resume", "LearningMoodleRunsResume")]
    public Task<IActionResult> Resume(string runId)
        => ChangeAsync(runId, () => _service.ResumeAsync(runId, HttpContext.RequestAborted), H["The run goes on where it was."]);

    /// <summary>
    /// Ends a run before its time.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>A redirect to the run.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/runs/{runId}/cancel", "LearningMoodleRunsCancel")]
    public Task<IActionResult> Cancel(string runId)
        => ChangeAsync(runId, () => _service.CancelAsync(runId, HttpContext.RequestAborted), H["The run was canceled. What was carried so far stays."]);

    /// <summary>
    /// Does one stage of a run again.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="kind">The kind of records.</param>
    /// <returns>A redirect to the run.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/runs/{runId}/repeat", "LearningMoodleRunsRepeat")]
    public Task<IActionResult> Repeat(string runId, string kind)
        => string.IsNullOrEmpty(kind)
            ? Task.FromResult<IActionResult>(BadRequest())
            : ChangeAsync(runId, () => _service.RepeatStageAsync(runId, kind, HttpContext.RequestAborted), H["The records are looked at again."]);

    private async Task<IActionResult> ChangeAsync(string runId, Func<Task<MoodleRunResult>> change, LocalizedHtmlString done)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await change();

        if (result.Error == MoodleRunErrors.NotFound)
        {
            return NotFound();
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(done);
            GoOn();
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", _text.DescribeRunError(result).Value]);
        }

        return RedirectToAction(nameof(Details), new { runId });
    }

    // Takes turns until the run has ended or waits for a person. When the site restarts in between, the background task
    // goes on with it.
    private static void GoOn()
    {
        var traceParent = TraceContextPropagation.Capture();

        ShellScope.AddDeferredTask(_ => HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(
            "moodle-move",
            traceParent,
            static (scope, parent) => DeferredWork.RunAsync(
                "moodle_move",
                parent,
                scope,
                job => TakeTurnsAsync(job.ServiceProvider))));
    }

    private static async Task TakeTurnsAsync(IServiceProvider services)
    {
        var runner = services.GetRequiredService<LeasedWorkRunner<MoodleRun>>();
        var stopping = services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        bool hasMore;

        do
        {
            var (done, turns) = await runner.RunDueAsync(stopping);

            hasMore = done + turns > 0;
        }
        while (hasMore && !stopping.IsCancellationRequested);
    }

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle);
}
