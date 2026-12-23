using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Controllers;

/// <summary>
/// Banking › ACH files: every bank file made on the site, what it holds and what became of it.
/// </summary>
[Admin]
[Feature(AchOriginationConstants.Features.AchOrigination)]
public sealed class AchFilesController : Controller
{
    private readonly IAchFileService _files;
    private readonly IAchOriginatedFileStore _store;
    private readonly IAchOriginatedEntryStore _entries;
    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IEnumerable<IAchFileTransport> _transports;
    private readonly ISourceAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IDisplayManager<AchOriginatedFile> _displayManager;
    private readonly IDisplayManager<AchFileRejectViewModel> _rejectDisplayManager;
    private readonly INotifier _notifier;
    private readonly IClock _clock;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public AchFilesController(
        IAchFileService files,
        IAchOriginatedFileStore store,
        IAchOriginatedEntryStore entries,
        INamedCatalog<AchOriginatorProfile> profiles,
        IEnumerable<IAchFileTransport> transports,
        ISourceAccessService access,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<AchOriginatedFile> displayManager,
        IDisplayManager<AchFileRejectViewModel> rejectDisplayManager,
        INotifier notifier,
        IClock clock,
        IHtmlLocalizer<AchFilesController> htmlLocalizer,
        IStringLocalizer<AchFilesController> stringLocalizer)
    {
        _files = files;
        _store = store;
        _entries = entries;
        _profiles = profiles;
        _transports = transports;
        _access = access;
        _authorizationService = authorizationService;
        _updateModelAccessor = updateModelAccessor;
        _displayManager = displayManager;
        _rejectDisplayManager = rejectDisplayManager;
        _notifier = notifier;
        _clock = clock;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("banking/ach-files", "AchFilesIndex")]
    public async Task<IActionResult> Index(
        AchFilesIndexViewModel filter,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, files) = await _store.ListPageAsync(
            new AchOriginatedFileQuery
            {
                Search = filter.Search,
                ProfileId = filter.ProfileId,
                Status = Enum.TryParse<AchFileStatus>(filter.Status, out var status) ? status : null,
                Access = await _access.GetFilterAsync(User, SourceAccessLevel.View, HttpContext.RequestAborted),
            },
            pager.GetStartIndex(),
            pager.PageSize,
            HttpContext.RequestAborted);

        filter.List = new AdminListContext<AchOriginatedFile>
        {
            Source = files,
            Pager = (IShape)await shapeFactory.PagerAsync(pager, count, RouteDataOf(("Search", filter.Search), ("ProfileId", filter.ProfileId), ("Status", filter.Status))),
            ToolbarActions = await shapeFactory.CreateAsync<AchFilesFiltersViewModel>("AchFilesFilters", async model =>
            {
                var profiles = await _profiles.GetAllAsync(HttpContext.RequestAborted);

                model.ProfileOptions =
                [
                    new SelectListItem(S["All ACH originators"], string.Empty),
                    .. profiles
                        .OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(profile => new SelectListItem(profile.Name, profile.ItemId, profile.ItemId == filter.ProfileId)),
                ];
                model.StatusOptions =
                [
                    new SelectListItem(S["All statuses"], string.Empty),
                    new SelectListItem(S["Not sent"], nameof(AchFileStatus.Created), filter.Status == nameof(AchFileStatus.Created)),
                    new SelectListItem(S["Being sent"], nameof(AchFileStatus.Transmitting), filter.Status == nameof(AchFileStatus.Transmitting)),
                    new SelectListItem(S["Sent"], nameof(AchFileStatus.Transmitted), filter.Status == nameof(AchFileStatus.Transmitted)),
                    new SelectListItem(S["Accepted by the bank"], nameof(AchFileStatus.Acknowledged), filter.Status == nameof(AchFileStatus.Acknowledged)),
                    new SelectListItem(S["Rejected or not sent"], nameof(AchFileStatus.Rejected), filter.Status == nameof(AchFileStatus.Rejected)),
                ];
            }),
        };

        return View(filter);
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("banking/ach-files", "AchFilesIndex")]
    public async Task<IActionResult> IndexFilterPost(AchFilesIndexViewModel filter)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            { nameof(filter.Search), filter.Search },
            { nameof(filter.ProfileId), filter.ProfileId },
            { nameof(filter.Status), filter.Status },
        });
    }

    [Admin("banking/ach-files/details/{id}", "AchFilesDetails")]
    public async Task<IActionResult> Details(
        string id,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles))
        {
            return Forbid();
        }

        if (await FindAsync(id, SourceAccessLevel.View) is not { } file)
        {
            return NotFound();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var entries = await _entries.ListByFileAsync(file.ItemId, HttpContext.RequestAborted);
        var canManage = (await _access.GetFilterAsync(User, SourceAccessLevel.Manage, HttpContext.RequestAborted)).Allows(file.SourceKind, file.AccessScope);
        var mayTransmit = await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.TransmitAchFiles);
        var mayDownload = await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.DownloadAchFiles);
        var canTransmit = mayTransmit && canManage;
        var profile = string.IsNullOrEmpty(file.ProfileId) ? null : await _profiles.FindByIdAsync(file.ProfileId, HttpContext.RequestAborted);

        return View(new AchFileDetailsViewModel
        {
            File = file,
            Shape = await _displayManager.BuildDisplayAsync(file, _updateModelAccessor.ModelUpdater, OrchardCoreConstants.DisplayType.Detail),
            Entries = new AdminListContext<AchOriginatedEntry>
            {
                Source = [.. entries.OrderBy(entry => entry.TraceNumber, StringComparer.Ordinal).Skip(pager.GetStartIndex()).Take(pager.PageSize)],
                Pager = (IShape)await shapeFactory.PagerAsync(pager, entries.Count, RouteDataOf(("id", file.ItemId))),
            },
            CanDownload = mayDownload && canManage,
            CanTransmit = canTransmit,
            IsBeingSent = AchFileStatuses.SendingUntilUtc(file) is { } until && until > _clock.UtcNow,
            MayBeAtBank = await _files.MayBeAtBankAsync(file, HttpContext.RequestAborted),
            CannotSendReason = file.Status == AchFileStatus.Created ? await _files.CheckSendAsync(file, HttpContext.RequestAborted) : null,
            TransportName = FindTransport(profile)?.DisplayName,
        });
    }

    /// <summary>
    /// Opens the file made for a record of another module, such as a disbursement batch.
    /// </summary>
    /// <param name="ownerKind">The kind of record.</param>
    /// <param name="groupId">The record.</param>
    [Admin("banking/ach-files/of/{ownerKind}/{groupId}", "AchFilesOf")]
    public async Task<IActionResult> Of(string ownerKind, string groupId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ViewAchFiles))
        {
            return Forbid();
        }

        if (await _files.FindByGroupAsync(ownerKind, groupId, HttpContext.RequestAborted) is not { } file)
        {
            if (!string.IsNullOrEmpty(ownerKind) && !string.IsNullOrEmpty(groupId) && await _store.FindRejectedByGroupAsync(ownerKind, groupId, HttpContext.RequestAborted) is { } rejected)
            {
                if ((await _access.GetFilterAsync(User, SourceAccessLevel.View, HttpContext.RequestAborted)).Allows(rejected.SourceKind, rejected.AccessScope))
                {
                    await _notifier.WarningAsync(H["The file was rejected or not sent. {0}", rejected.RejectionReason ?? string.Empty]);
                }

                return RedirectToAction(nameof(Details), new { id = rejected.ItemId });
            }

            await _notifier.WarningAsync(H["No ACH file is recorded for it: its bank file was made before files were recorded."]);

            return RedirectToAction(nameof(Index));
        }

        return RedirectToAction(nameof(Details), new { id = file.ItemId });
    }

    // A download is recorded, and keeps the site from sending the file: it is never a plain link.
    [HttpPost]
    [Admin("banking/ach-files/download/{id}", "AchFilesDownload")]
    public async Task<IActionResult> Download(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.DownloadAchFiles))
        {
            return Forbid();
        }

        if (await FindAsync(id, SourceAccessLevel.Manage) is not { } file)
        {
            return NotFound();
        }

        if (file.Status == AchFileStatus.Rejected)
        {
            await _notifier.WarningAsync(H["The file was rejected or not sent, so it can't be downloaded: its payments may be in another file."]);

            return RedirectToAction(nameof(Details), new { id = file.ItemId });
        }

        if (await _files.DownloadAsync(file.ItemId, HttpContext.RequestAborted) is not { } content)
        {
            if (file.Status == AchFileStatus.Created && file.DownloadedUtc is null && await _files.CheckSendAsync(file, HttpContext.RequestAborted) is { } refusal)
            {
                await _notifier.WarningAsync(H["{0}", refusal]);

                return RedirectToAction(nameof(Details), new { id = file.ItemId });
            }

            await _notifier.WarningAsync(H["The file can't be downloaded: it can't be read, it is being sent or changed, or a payment in it must not go to the bank any more. Reject the file if one of its payments was stopped, or try again in a moment."]);

            return RedirectToAction(nameof(Details), new { id = file.ItemId });
        }

        // The file holds full account numbers: it is never cached, and each download is recorded.
        Response.Headers.CacheControl = "no-store";

        return File(content, "text/plain", file.FileName);
    }

    [HttpPost]
    [Admin("banking/ach-files/send/{id}", "AchFilesSend")]
    public Task<IActionResult> Send(string id)
        => ChangeAsync(id, AchOriginationPermissions.TransmitAchFiles, file => _files.TransmitAsync(file.ItemId, HttpContext.RequestAborted), H["The file was sent to the bank."]);

    [HttpPost]
    [Admin("banking/ach-files/not-uploaded/{id}", "AchFilesNotUploaded")]
    public Task<IActionResult> NotUploaded(string id)
        => ChangeAsync(id, AchOriginationPermissions.TransmitAchFiles, file => _files.ConfirmNotUploadedAsync(file.ItemId, HttpContext.RequestAborted), H["The file is recorded as not uploaded and waits to be sent."]);

    [HttpPost]
    [Admin("banking/ach-files/mark-sent/{id}", "AchFilesMarkSent")]
    public Task<IActionResult> MarkSent(string id)
        => ChangeAsync(id, AchOriginationPermissions.TransmitAchFiles, file => _files.MarkTransmittedAsync(file.ItemId, cancellationToken: HttpContext.RequestAborted), H["The file is recorded as sent to the bank."]);

    [HttpPost]
    [Admin("banking/ach-files/acknowledge/{id}", "AchFilesAcknowledge")]
    public Task<IActionResult> Acknowledge(string id)
        => ChangeAsync(id, AchOriginationPermissions.TransmitAchFiles, file => _files.AcknowledgeAsync(file.ItemId, HttpContext.RequestAborted), H["The file is recorded as accepted by the bank."]);

    [HttpPost]
    [Admin("banking/ach-files/reopen/{id}", "AchFilesReopen")]
    public Task<IActionResult> Reopen(string id)
        => ChangeAsync(id, AchOriginationPermissions.TransmitAchFiles, file => _files.ReopenAsync(file.ItemId, HttpContext.RequestAborted), H["The file waits to be sent again."]);

    [Admin("banking/ach-files/reject/{id}", "AchFilesReject")]
    public async Task<IActionResult> Reject(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.TransmitAchFiles))
        {
            return Forbid();
        }

        if (await FindAsync(id, SourceAccessLevel.Manage) is not { } file)
        {
            return NotFound();
        }

        return View(await RejectEditorAsync(new AchFileRejectViewModel { File = file }));
    }

    [HttpPost]
    [ActionName(nameof(Reject))]
    [Admin("banking/ach-files/reject/{id}", "AchFilesReject")]
    public async Task<IActionResult> RejectPost(string id, AchFileRejectViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.TransmitAchFiles))
        {
            return Forbid();
        }

        if (await FindAsync(id, SourceAccessLevel.Manage) is not { } file)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(model.Reason))
        {
            ModelState.AddModelError(nameof(model.Reason), S["Enter why the file was rejected or not sent."]);
        }

        if ((file.Status != AchFileStatus.Created || file.DownloadedUtc is not null) && !model.NotProcessed)
        {
            ModelState.AddModelError(nameof(model.NotProcessed), S["Ask the bank first, then confirm that it did not process the file."]);
        }

        if (ModelState.IsValid && await _files.RejectAsync(file.ItemId, model.Reason, model.NotProcessed, HttpContext.RequestAborted) is { Succeeded: false } refused)
        {
            ModelState.AddModelError(string.Empty, refused.Message);
        }

        if (!ModelState.IsValid)
        {
            model.File = file;

            return View(await RejectEditorAsync(model));
        }

        await _notifier.SuccessAsync(H["The file is recorded as rejected or not sent, and its payments are closed. Make them again to pay them."]);

        return RedirectToAction(nameof(Details), new { id = file.ItemId });
    }

    private async Task<IActionResult> ChangeAsync(string id, Permission permission, Func<AchOriginatedFile, Task<AchFileActionResult>> change, LocalizedHtmlString succeeded)
    {
        if (!await _authorizationService.AuthorizeAsync(User, permission))
        {
            return Forbid();
        }

        if (await FindAsync(id, SourceAccessLevel.Manage) is not { } file)
        {
            return NotFound();
        }

        var result = await change(file);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(succeeded);
        }
        else
        {
            await _notifier.WarningAsync(H["{0}", result.Message]);
        }

        return RedirectToAction(nameof(Details), new { id = file.ItemId });
    }

    private async Task<AchFileRejectViewModel> RejectEditorAsync(AchFileRejectViewModel model)
    {
        model.Editor = await _rejectDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }

    // A file of a source the person may not see reads as one that does not exist.
    private async Task<AchOriginatedFile> FindAsync(string id, SourceAccessLevel level)
    {
        if (await _files.FindByIdAsync(id, HttpContext.RequestAborted) is not { } file)
        {
            return null;
        }

        return (await _access.GetFilterAsync(User, level, HttpContext.RequestAborted)).Allows(file.SourceKind, file.AccessScope) ? file : null;
    }

    // Only a way that sends by itself is offered as a button: by hand, the file is downloaded and marked sent.
    private IAchFileTransport FindTransport(AchOriginatorProfile profile)
        => string.IsNullOrEmpty(profile?.TransportName) || profile.TransportName == ManualAchFileTransport.TransportName
            ? null
            : _transports.FirstOrDefault(transport => string.Equals(transport.Name, profile.TransportName, StringComparison.Ordinal));

    private static RouteData RouteDataOf(params (string Key, string Value)[] values)
    {
        var routeData = new RouteData();

        foreach (var (key, value) in values)
        {
            if (!string.IsNullOrEmpty(value))
            {
                routeData.Values[key] = value;
            }
        }

        return routeData;
    }
}
