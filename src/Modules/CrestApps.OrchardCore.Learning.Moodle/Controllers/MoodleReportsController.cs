using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// What a run did: its report, the summary for the owner, and every record with its outcome.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodleReportsController : Controller
{
    private readonly MoodleReportPages _pages;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReportsController"/> class.
    /// </summary>
    /// <param name="pages">Gathers what the pages show.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="clock">The clock.</param>
    public MoodleReportsController(
        MoodleReportPages pages,
        IAuthorizationService authorizationService,
        IClock clock)
    {
        _pages = pages;
        _authorizationService = authorizationService;
        _clock = clock;
    }

    /// <summary>
    /// Shows the report of a run.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/runs/{runId}/report", "LearningMoodleReport")]
    public Task<IActionResult> Index(string runId)
        => ShowAsync(runId, nameof(Index));

    /// <summary>
    /// Shows the report of a run on one page that can be printed, for the owner of the site.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/runs/{runId}/summary", "LearningMoodleReportSummary")]
    public Task<IActionResult> Summary(string runId)
        => ShowAsync(runId, nameof(Summary));

    /// <summary>
    /// Keeps whether something on the list of things to finish is done.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="key">What it is.</param>
    /// <param name="isDone">Whether it is done.</param>
    /// <returns>An empty answer.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/runs/{runId}/report/mark", "LearningMoodleReportMark")]
    public async Task<IActionResult> Mark(string runId, [FromForm] string key, [FromForm] bool isDone)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(key) || await _pages.FindRunAsync(runId, HttpContext.RequestAborted) is not { } run)
        {
            return NotFound();
        }

        return await _pages.MarkAsync(run, key, isDone, User.FindFirstValue(ClaimTypes.NameIdentifier), _clock.UtcNow, HttpContext.RequestAborted)
            ? NoContent()
            : Conflict();
    }

    /// <summary>
    /// Lists the records of a run.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [HttpGet]
    [Admin("learning/moodle/runs/{runId}/records", "LearningMoodleRecords")]
    public async Task<IActionResult> Records(
        MoodleRecordsViewModel model,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if ((model.Run = await _pages.FindRunAsync(model.RunId, HttpContext.RequestAborted)) is null)
        {
            return NotFound();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var count = await _pages.FillRecordsAsync(model, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        model.List.Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary
        {
            ["kind"] = model.Kind,
            ["outcome"] = model.Outcome,
            ["reason"] = model.Reason,
            ["course"] = model.Course,
        });
        model.List.ToolbarActions = await shapeFactory.CreateAsync("MoodleRecordFilters", Arguments.From(new { ListModel = model }));

        return View(model);
    }

    /// <summary>
    /// Downloads the records of a run that match the filters.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <param name="extension">The ending of the file.</param>
    /// <returns>The file.</returns>
    [HttpGet]
    [Admin("learning/moodle/runs/{runId}/records/download", "LearningMoodleRecordsDownload")]
    public async Task<IActionResult> Download(MoodleRecordsViewModel model, string extension)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if ((model.Run = await _pages.FindRunAsync(model.RunId, HttpContext.RequestAborted)) is null
            || await _pages.WriteRecordsAsync(model, extension ?? string.Empty, HttpContext.RequestAborted) is not { } file)
        {
            return NotFound();
        }

        var name = "moodle-records-" + model.Run.ItemId + extension.ToLowerInvariant();

        return File(file, new FileExtensionContentTypeProvider().TryGetContentType(name, out var type) ? type : "application/octet-stream", name);
    }

    private async Task<IActionResult> ShowAsync(string runId, string view)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        return await _pages.BuildReportAsync(runId, HttpContext.RequestAborted) is { } model ? View(view, model) : NotFound();
    }

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle);
}
