using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// Shows what was kept of Moodle courses to the people who teach them here.
/// </summary>
[Admin]
[Feature(MoodleConstants.ArchiveFeature)]
public sealed class MoodleArchiveController : Controller
{
    private readonly MoodleArchivePages _pages;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveController"/> class.
    /// </summary>
    /// <param name="pages">Gathers what the pages show.</param>
    public MoodleArchiveController(MoodleArchivePages pages)
    {
        _pages = pages;
    }

    /// <summary>
    /// Lists the archive.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [HttpGet]
    [Admin("learning/moodle-archive", "LearningMoodleArchive")]
    public async Task<IActionResult> Index(
        MoodleArchiveViewModel model,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var pager = new Pager(pagerParameters, pagerOptions.Value);

        if (await _pages.FillAsync(model, User, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted) is not { } count)
        {
            return Forbid();
        }

        model.List.Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary
        {
            ["search"] = model.Search,
            ["course"] = model.Course,
            ["kind"] = model.Kind,
        });
        model.List.ToolbarActions = await shapeFactory.CreateAsync("MoodleArchiveFilters", Arguments.From(new { ListModel = model }));

        return View(model);
    }

    /// <summary>
    /// Shows an item of the archive.
    /// </summary>
    /// <param name="id">The item.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle-archive/{id}", "LearningMoodleArchiveItem")]
    public async Task<IActionResult> Details(string id)
        => await _pages.BuildAsync(id, User, file => Url.Action(nameof(Download), new { id, fileId = file.FileId }), HttpContext.RequestAborted) is { } model
            ? View(model)
            : NotFound();

    /// <summary>
    /// Opens a file of an item. A picture is shown, and anything else is saved by the browser.
    /// </summary>
    /// <param name="id">The item.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="store">The archive.</param>
    /// <param name="links">The links of the protected area, which ask its policy who may read.</param>
    /// <returns>The file.</returns>
    [HttpGet]
    [Admin("learning/moodle-archive/{id}/files/{fileId}", "LearningMoodleArchiveFile")]
    public async Task<IActionResult> Download(
        string id,
        string fileId,
        [FromServices] IMoodleArchiveStore store,
        [FromServices] IProtectedFileLinks<MoodleArchiveFiles> links)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(fileId)
            || await links.OpenAsync(links.CreateToken(fileId, id, TimeSpan.FromMinutes(1)), User, HttpContext.RequestAborted) is not { } opened)
        {
            return NotFound();
        }

        var file = (await store.FindByIdAsync(id, HttpContext.RequestAborted))?.Posts.SelectMany(post => post.Files).FirstOrDefault(file => file.FileId == fileId);

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";

        return file?.ImageType is { } type
            ? File(opened.Content, type)
            : File(opened.Content, "application/octet-stream", opened.File.FileName);
    }
}
