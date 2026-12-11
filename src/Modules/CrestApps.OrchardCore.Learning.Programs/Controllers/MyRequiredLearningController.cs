using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Programs.Drivers;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs.Controllers;

/// <summary>
/// The learner's required learning and learning paths.
/// </summary>
[Authorize]
public sealed class MyRequiredLearningController : Controller
{
    private readonly MyRequiredLearningReader _reader;
    private readonly IContentManager _contentManager;
    private readonly ILocalClock _localClock;

    public MyRequiredLearningController(MyRequiredLearningReader reader, IContentManager contentManager, ILocalClock localClock)
    {
        _reader = reader;
        _contentManager = contentManager;
        _localClock = localClock;
    }

    /// <summary>
    /// Lists what is required of the signed-in person and the paths they are on.
    /// </summary>
    [HttpGet]
    [Route("learning/required")]
    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var required = new List<MyRequiredLearningItem>();

        foreach (var item in await _reader.ListRequiredAsync(userId, HttpContext.RequestAborted))
        {
            required.Add(new MyRequiredLearningItem
            {
                Assignment = item.Assignment,
                Name = item.Name,
                TargetKind = item.TargetKind,
                TargetId = item.TargetId,
                Due = await ProgramsDates.FormatAsync(_localClock, item.Assignment.DueUtc),
            });
        }

        var paths = new List<MyLearningPathItem>();

        foreach (var item in await _reader.ListPathsAsync(userId, HttpContext.RequestAborted))
        {
            var route = await _contentManager.PopulateAspectAsync<ContentItemMetadata>(item.Path);

            paths.Add(new MyLearningPathItem
            {
                Progress = item.Progress,
                Title = item.Path.DisplayText,
                Url = route.DisplayRouteValues is null ? null : Url.RouteUrl(route.DisplayRouteValues),
                StageCount = item.StageCount,
            });
        }

        return View(new MyRequiredLearningViewModel
        {
            Required = required,
            Paths = paths,
        });
    }
}
