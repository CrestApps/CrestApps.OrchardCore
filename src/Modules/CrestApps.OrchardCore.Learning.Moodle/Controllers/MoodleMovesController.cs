using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Filters;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Invitations;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// The moves from Moodle: their course backups and where they stand.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodleMovesController : Controller
{
    private const int MaximumRuns = 50;

    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleSourceService _service;
    private readonly IAuthorizationService _authorizationService;
    private readonly ContentImportOptions _uploads;
    private readonly INotifier _notifier;
    private readonly MoodleLedgerText _text;

    private readonly IHtmlLocalizer H;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMovesController"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="service">Changes the sources.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="uploads">The upload limits.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="text">Says what went wrong.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoodleMovesController(
        IMoodleSourceStore sources,
        IMoodleSourceService service,
        IAuthorizationService authorizationService,
        IOptions<ContentImportOptions> uploads,
        INotifier notifier,
        MoodleLedgerText text,
        IHtmlLocalizer<MoodleMovesController> htmlLocalizer,
        IStringLocalizer<MoodleMovesController> stringLocalizer)
    {
        _sources = sources;
        _service = service;
        _authorizationService = authorizationService;
        _uploads = uploads.Value;
        _notifier = notifier;
        _text = text;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the moves, the newest first.
    /// </summary>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [HttpGet]
    [Admin("learning/moodle", "LearningMoodleMoves")]
    public async Task<IActionResult> Index(
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, sources) = await _sources.PageNewestAsync(pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        return View(new MoodleMovesViewModel
        {
            List = new AdminListContext<MoodleSource>
            {
                Source = sources,
                Pager = await shapeFactory.PagerAsync(pager, count),
            },
        });
    }

    /// <summary>
    /// Shows the upload form of a new move.
    /// </summary>
    /// <param name="packages">What the page shows of packages.</param>
    /// <returns>The form.</returns>
    [HttpGet]
    [Admin("learning/moodle/new", "LearningMoodleMovesCreate")]
    public async Task<IActionResult> Create([FromServices] MoodlePackagePages packages)
        => await AuthorizeAsync()
            ? View(new MoodleNewMoveViewModel
            {
                Package = packages.BuildUpload(null),
                ServerPackages = await packages.BuildServerPackagesAsync(null, HttpContext.RequestAborted),
                Courses = CreateUpload(null),
            })
            : Forbid();

    /// <summary>
    /// Takes one course backup, or a part of it. The first backup of a new move makes the move.
    /// </summary>
    /// <param name="sourceId">The source, or empty for a new one.</param>
    /// <param name="chunks">Puts the parts of a file together.</param>
    /// <returns>The source the backup was added to, or why it was not.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ContentTransferUploadSizeLimit]
    [Admin("learning/moodle/upload", "LearningMoodleMovesUpload")]
    public async Task<IActionResult> Upload([FromForm] string sourceId, [FromServices] IContentTransferChunkFileUploadService chunks)
        => await AuthorizeAsync()
            ? await chunks.ProcessRequestAsync(
                Request,
                (_, _, _) => Task.FromResult<IActionResult>(Ok(new { })),
                files => AddAsync(sourceId, files.FirstOrDefault()),
                error => Task.FromResult<IActionResult>(RefuseUpload(error)))
            : Forbid();

    /// <summary>
    /// Shows a move.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <param name="pages">Gathers what the page shows.</param>
    /// <param name="packages">What the page shows of packages.</param>
    /// <param name="cleaner">Says when the uploaded files are deleted.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/{id}", "LearningMoodleMovesDetails")]
    public async Task<IActionResult> Details(
        string id,
        [FromServices] MoodleMovePages pages,
        [FromServices] MoodlePackagePages packages,
        [FromServices] MoodleSourceCleaner cleaner,
        [FromServices] MoodleInvitationService invitations)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _sources.FindByIdAsync(id, HttpContext.RequestAborted) is not { } source)
        {
            return NotFound();
        }

        var model = await pages.BuildMoveAsync(source, MaximumRuns, HttpContext.RequestAborted);
        model.Upload = CreateUpload(source.ItemId);
        model.DeletionUtc = await cleaner.GetDeletionTimeAsync(source, HttpContext.RequestAborted);
        await packages.AddAsync(model, HttpContext.RequestAborted);

        if (model.CanCompare)
        {
            var waves = await invitations.GetWavesAsync(source, HttpContext.RequestAborted);

            model.Invitations = new AdminListContext<MoodleInvitationRow> { Source = [.. waves.Select(wave => new MoodleInvitationRow { SourceId = source.ItemId, Wave = wave })] };
        }

        return View(model);
    }

    /// <summary>
    /// Takes a backup away.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <param name="fileId">The backup.</param>
    /// <returns>A redirect to the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/files/{fileId}/remove", "LearningMoodleMovesRemoveFile")]
    public async Task<IActionResult> RemoveFile(string id, string fileId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await _service.RemoveFileAsync(id, fileId, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The backup '{0}' was removed.", result.File.Name]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", _text.DescribeBackupError(result.Error, result.ErrorDetail).Value]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Deletes a move with its backups. What its runs carried stays.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/delete", "LearningMoodleMovesDelete")]
    public async Task<IActionResult> Delete(string id, [FromServices] MoodleInvitationService invitations)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var source = await _sources.FindByIdAsync(id, HttpContext.RequestAborted);
        var result = await _service.DeleteAsync(id, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await invitations.StopAllAsync(source, HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["The uploaded files were deleted. What was carried from them stays."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", _text.DescribeBackupError(result.Error, result.ErrorDetail).Value]);
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> AddAsync(string sourceId, IFormFile file)
    {
        if (file is null or { Length: 0 })
        {
            return BadRequest(new { error = S["The file is empty."].Value });
        }

        if (_uploads.MaxUploadFileSize > 0 && file.Length > _uploads.MaxUploadFileSize)
        {
            return RefuseUpload(ContentTransferUploadError.MaxFileSizeExceeded);
        }

        var isNew = string.IsNullOrEmpty(sourceId);

        if (isNew)
        {
            sourceId = (await _service.CreateAsync(null, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted)).ItemId;
        }

        MoodleSourceResult result;

        await using (var content = file.OpenReadStream())
        {
            result = await _service.AddFileAsync(sourceId, file.FileName, content, HttpContext.RequestAborted);
        }

        if (!result.Succeeded)
        {
            if (isNew)
            {
                // A move begins with a backup that can be read, so a refused one leaves nothing behind.
                await _service.DeleteAsync(sourceId, CancellationToken.None);
            }

            return BadRequest(new { error = _text.DescribeBackupError(result.Error, result.ErrorDetail).Value });
        }

        return Ok(new { success = true, sourceId, url = Url.Action(nameof(Details), new { id = sourceId }) });
    }

    private ObjectResult RefuseUpload(ContentTransferUploadError error)
        => error switch
        {
            ContentTransferUploadError.MaxFileSizeExceeded => StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = S["The file is larger than this site takes."].Value }),
            ContentTransferUploadError.MaxChunkSizeExceeded => StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = S["A part of the file is larger than this site takes."].Value }),
            _ => BadRequest(new { error = S["The upload did not arrive whole. Try again."].Value }),
        };

    private MoodleUploadViewModel CreateUpload(string sourceId)
        => new()
        {
            SourceId = sourceId,
            MaxFileSize = _uploads.MaxUploadFileSize,
            MaxChunkSize = _uploads.MaxUploadChunkSize,
        };

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle);
}
