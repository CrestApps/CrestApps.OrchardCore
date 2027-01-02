using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Filters;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// Takes in the package of a whole Moodle site: its manifest first, then each of its volumes in parts.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodlePackagesController : Controller
{
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodlePackageService _packages;
    private readonly MoodlePackagePages _pages;
    private readonly IAuthorizationService _authorizationService;
    private readonly ContentImportOptions _uploads;
    private readonly INotifier _notifier;
    private readonly MoodleLedgerText _text;

    private readonly IHtmlLocalizer H;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackagesController"/> class.
    /// </summary>
    /// <param name="sources">The moves.</param>
    /// <param name="packages">The packages.</param>
    /// <param name="pages">What the pages show of them.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="uploads">The limits of an upload.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="text">Says why something was refused.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoodlePackagesController(
        IMoodleSourceStore sources,
        IMoodlePackageService packages,
        MoodlePackagePages pages,
        IAuthorizationService authorizationService,
        IOptions<ContentImportOptions> uploads,
        INotifier notifier,
        MoodleLedgerText text,
        IHtmlLocalizer<MoodlePackagesController> htmlLocalizer,
        IStringLocalizer<MoodlePackagesController> stringLocalizer)
    {
        _sources = sources;
        _packages = packages;
        _pages = pages;
        _authorizationService = authorizationService;
        _uploads = uploads.Value;
        _notifier = notifier;
        _text = text;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Adds a package by its manifest, and says which volumes belong to it.
    /// </summary>
    /// <param name="sourceId">The move to add it to, or nothing for the one of its Moodle site.</param>
    /// <param name="file">The manifest.</param>
    /// <returns>The package with its volumes, or why it was refused, as JSON.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/packages", "LearningMoodlePackagesAdd")]
    public async Task<IActionResult> Add(string sourceId, IFormFile file)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (file is null or { Length: 0 or > SitePackageFormat.MaximumManifestSize })
        {
            return BadRequest(new { error = _text.DescribeBackupError(SitePackageErrors.NotAManifest, null).Value });
        }

        await using var manifest = file.OpenReadStream();

        return Describe(await _packages.AddAsync(sourceId, manifest, UserId, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Adds a package that is in the folder of the server.
    /// </summary>
    /// <param name="sourceId">The move to add it to, or nothing for the one of its Moodle site.</param>
    /// <param name="packageId">The package.</param>
    /// <returns>The page of the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/server-packages/{packageId}/add", "LearningMoodlePackagesAddFromServer")]
    public async Task<IActionResult> AddFromServer(string sourceId, string packageId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await _packages.AddFromServerAsync(sourceId, packageId, UserId, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            await NotifyAsync(result);

            return string.IsNullOrEmpty(sourceId) ? RedirectToAction("Create", "MoodleMoves") : ToMove(sourceId);
        }

        return ToMove(result.Source.ItemId);
    }

    /// <summary>
    /// Says which volumes of a package are here, and how much of the others has arrived.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <returns>The volumes, as JSON.</returns>
    [HttpGet]
    [Admin("learning/moodle/{id}/packages/{packageId}/volumes", "LearningMoodlePackagesVolumes")]
    public async Task<IActionResult> Volumes(string id, string packageId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var source = await _sources.FindByIdAsync(id, HttpContext.RequestAborted);

        return source?.Packages.FirstOrDefault(package => package.Id == packageId) is { } package
            ? Describe(new MoodleSourceResult { Source = source, Package = package })
            : NotFound();
    }

    /// <summary>
    /// Takes a volume of a package, or a part of one.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="chunks">Puts the parts together.</param>
    /// <returns>The package, or why the volume was refused, as JSON.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ContentTransferUploadSizeLimit]
    [Admin("learning/moodle/{id}/packages/{packageId}/upload", "LearningMoodlePackagesUpload")]
    public async Task<IActionResult> Upload(string id, string packageId, [FromServices] IContentTransferChunkFileUploadService chunks)
        => await AuthorizeAsync()
            ? await chunks.ProcessRequestAsync(
                Request,
                (_, _, _) => Task.FromResult<IActionResult>(Ok(new { })),
                files => AddVolumeAsync(id, packageId, files.FirstOrDefault()),
                error => Task.FromResult<IActionResult>(Refuse(error)))
            : Forbid();

    /// <summary>
    /// Keeps the passphrase of a package.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="passphrase">The passphrase.</param>
    /// <returns>The page of the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/packages/{packageId}/passphrase", "LearningMoodlePackagesPassphrase")]
    public async Task<IActionResult> SetPassphrase(string id, string packageId, string passphrase)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await _packages.SetPassphraseAsync(id, packageId, passphrase, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The passphrase is right. It is kept encrypted, and deleted with the package."]);
        }
        else
        {
            await NotifyAsync(result);
        }

        return ToMove(id);
    }

    /// <summary>
    /// Adds a pepper of the Moodle site, which its passwords can't be checked without.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="pepper">The pepper.</param>
    /// <param name="peppers">The peppers.</param>
    /// <returns>The page of the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/peppers", "LearningMoodlePackagesAddPepper")]
    public async Task<IActionResult> AddPepper(string id, string pepper, [FromServices] MoodlePeppers peppers)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(pepper))
        {
            await _notifier.ErrorAsync(H["Enter the pepper."]);
        }
        else if (await peppers.AddAsync(id, pepper, HttpContext.RequestAborted) is { Succeeded: false } refused)
        {
            await NotifyAsync(refused);
        }
        else
        {
            await _notifier.SuccessAsync(H["The pepper is kept encrypted, and deleted with the package. Nobody can see it again."]);
        }

        return ToMove(id);
    }

    /// <summary>
    /// Deletes the peppers.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="peppers">The peppers.</param>
    /// <returns>The page of the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/peppers/delete", "LearningMoodlePackagesDeletePeppers")]
    public async Task<IActionResult> DeletePeppers(string id, [FromServices] MoodlePeppers peppers)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await peppers.DeleteAsync(id, HttpContext.RequestAborted) is { Succeeded: false } refused)
        {
            await NotifyAsync(refused);
        }
        else
        {
            await _notifier.SuccessAsync(H["The peppers were deleted."]);
        }

        return ToMove(id);
    }

    /// <summary>
    /// Removes a package.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <returns>The page of the move.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("learning/moodle/{id}/packages/{packageId}/remove", "LearningMoodlePackagesRemove")]
    public async Task<IActionResult> Remove(string id, string packageId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var result = await _packages.RemoveAsync(id, packageId, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The package was removed. What was carried from it stays."]);
        }
        else
        {
            await NotifyAsync(result);
        }

        return ToMove(id);
    }

    /// <summary>
    /// Says whether the package of a move can be read yet.
    /// </summary>
    /// <param name="id">The move.</param>
    /// <returns>The part of the page that says so.</returns>
    [HttpGet]
    [Admin("learning/moodle/{id}/package-state", "LearningMoodlePackagesState")]
    public async Task<IActionResult> State(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        return await _sources.FindByIdAsync(id, HttpContext.RequestAborted) is { } source && source.GetPackage() is not null
            ? PartialView("_MoodlePackageState", await _pages.GetStateAsync(source, HttpContext.RequestAborted))
            : NotFound();
    }

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<IActionResult> AddVolumeAsync(string id, string packageId, IFormFile file)
    {
        if (file is null or { Length: 0 })
        {
            return BadRequest(new { error = S["The file is empty."].Value });
        }

        if (_uploads.MaxUploadFileSize > 0 && file.Length > _uploads.MaxUploadFileSize)
        {
            return Refuse(ContentTransferUploadError.MaxFileSizeExceeded);
        }

        await using var content = file.OpenReadStream();

        return Describe(await _packages.AddVolumeAsync(id, packageId, Path.GetFileName(file.FileName), content, HttpContext.RequestAborted));
    }

    private ObjectResult Describe(MoodleSourceResult result)
        => result.Succeeded
            ? Ok(new
            {
                url = Url.Action("Details", "MoodleMoves", new { id = result.Source.ItemId }),
                uploadUrl = Url.Action(nameof(Upload), new { id = result.Source.ItemId, packageId = result.Package.Id }),
                stateUrl = Url.Action(nameof(Volumes), new { id = result.Source.ItemId, packageId = result.Package.Id }),
                volumes = _pages.DescribeVolumes(result.Source, result.Package, UserId),
            })
            : BadRequest(new { error = _text.DescribeBackupError(result.Error, result.ErrorDetail).Value });

    private ObjectResult Refuse(ContentTransferUploadError error)
        => error switch
        {
            ContentTransferUploadError.MaxFileSizeExceeded => StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = S["The file is larger than this site takes."].Value }),
            ContentTransferUploadError.MaxChunkSizeExceeded => StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = S["A part of the file is larger than this site takes."].Value }),
            _ => BadRequest(new { error = S["The upload did not arrive whole. Try again."].Value }),
        };

    private ValueTask NotifyAsync(MoodleSourceResult result)
        => _notifier.ErrorAsync(H["{0}", _text.DescribeBackupError(result.Error, result.ErrorDetail).Value]);

    private RedirectToActionResult ToMove(string id)
        => RedirectToAction("Details", "MoodleMoves", new { id });

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle);
}
