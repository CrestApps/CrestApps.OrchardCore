using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Skills.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Skills.Controllers;

/// <summary>
/// The certificates people hold: the list with its filters, the queue of certificates waiting for a check, the editor,
/// checking, turning down and withdrawing.
/// </summary>
public sealed class CertificationRecordsController : Controller
{
    private const int ExpiringDays = 60;

    private readonly IAuthorizationService _authorizationService;
    private readonly ICertificationRecordService _recordService;
    private readonly ICertificationManager _certificationManager;
    private readonly UserManager<IUser> _userManager;
    private readonly IDisplayNameProvider _displayNameProvider;
    private readonly IClock _clock;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<CertificationRecordEditViewModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IAttachmentService _attachmentService;
    private readonly CertificateDocumentUploader _documentUploader;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificationRecordsController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="recordService">The certification record service.</param>
    /// <param name="certificationManager">The certification manager.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="displayNameProvider">The display name provider.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="displayManager">The display manager of the certificate editor.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="attachmentService">The attachment service, which keeps the copies of certificates.</param>
    /// <param name="documentUploader">Attaches the copies of certificates.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CertificationRecordsController(
        IAuthorizationService authorizationService,
        ICertificationRecordService recordService,
        ICertificationManager certificationManager,
        UserManager<IUser> userManager,
        IDisplayNameProvider displayNameProvider,
        IClock clock,
        INotifier notifier,
        IDisplayManager<CertificationRecordEditViewModel> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IAttachmentService attachmentService,
        CertificateDocumentUploader documentUploader,
        IHtmlLocalizer<CertificationRecordsController> htmlLocalizer,
        IStringLocalizer<CertificationRecordsController> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _recordService = recordService;
        _certificationManager = certificationManager;
        _userManager = userManager;
        _displayNameProvider = displayNameProvider;
        _clock = clock;
        _notifier = notifier;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _attachmentService = attachmentService;
        _documentUploader = documentUploader;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists certificates.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="siteService">The site service.</param>
    /// <returns>The list.</returns>
    [Admin("certificates", "CertificationRecords")]
    public async Task<IActionResult> Index(
        SkillsListViewModel model,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] ISiteService siteService)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.ViewSkills))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = new CertificationRecordQuery
        {
            Search = model.Search,
            CertificationId = string.IsNullOrEmpty(model.CertificationId) ? null : model.CertificationId,
            Status = Enum.TryParse<CertificationStatus>(model.Status, out var status) ? status : null,
        };

        if (model.Expiring)
        {
            var today = await TodayAsync(siteService);

            query.ExpiresOnOrBefore = today.AddDays(ExpiringDays);
            query.Status ??= CertificationStatus.Valid;
        }

        var (count, records) = await _recordService.PageAsync(query, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        model.List = new AdminListContext<CertificationRecord>
        {
            Source = records.ToList(),
            Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary
            {
                { "search", model.Search },
                { "certificationId", model.CertificationId },
                { "status", model.Status },
                { "expiring", model.Expiring },
            }),
        };

        model.CertificationOptions = await CertificationOptionsAsync(model.CertificationId);
        model.StatusOptions = StatusOptions(model.Status);

        return View(model);
    }

    /// <summary>
    /// Lists the certificates waiting for a check, such as the ones people added themselves, so they are checked or
    /// turned down.
    /// </summary>
    /// <param name="model">The filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The queue.</returns>
    [Admin("certificates/queue", "CertificationRecordsQueue")]
    public async Task<IActionResult> Queue(
        SkillsListViewModel model,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = new CertificationRecordQuery
        {
            Search = model.Search,
            CertificationId = string.IsNullOrEmpty(model.CertificationId) ? null : model.CertificationId,
            Status = CertificationStatus.Pending,
        };

        var (count, records) = await _recordService.PageAsync(query, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        model.Status = nameof(CertificationStatus.Pending);
        model.List = new AdminListContext<CertificationRecord>
        {
            Source = records.ToList(),
            Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary
            {
                { "search", model.Search },
                { "certificationId", model.CertificationId },
            }),
        };

        model.CertificationOptions = await CertificationOptionsAsync(model.CertificationId);

        return View(model);
    }

    /// <summary>
    /// Shows the editor of a new or existing certificate.
    /// </summary>
    /// <param name="id">The record id, or empty for a new one.</param>
    /// <param name="userId">The user a new certificate belongs to.</param>
    /// <param name="certificationId">The certification of a new certificate, such as one a requirement asks for.</param>
    /// <returns>The editor.</returns>
    [Admin("certificates/edit/{id?}", "CertificationRecordsEdit")]
    public async Task<IActionResult> Edit(string id, string userId, string certificationId = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var record = string.IsNullOrEmpty(id)
            ? new CertificationRecord { SubjectKind = SkillSubjectKind.User, SubjectId = userId, CertificationId = certificationId }
            : await _recordService.FindByIdAsync(id);

        if (record is null)
        {
            return NotFound();
        }

        if (!string.IsNullOrEmpty(record.VerificationCode))
        {
            return await IssuedRecordRefusal();
        }

        var model = new CertificationRecordEditViewModel
        {
            Id = record.ItemId,
            UserId = record.SubjectKind == SkillSubjectKind.User ? record.SubjectId : null,
            HeldByWorker = record.SubjectKind == SkillSubjectKind.Staff,
            SubjectName = record.SubjectName,
            CertificationId = record.CertificationId,
            Number = record.Number,
            IssuedOn = record.IssuedOn,
            ExpiresOn = record.ExpiresOn,
            Status = record.Status.ToString(),
            Notes = record.Notes,
        };

        await FillAsync(model);
        await FillDocumentAsync(model, record);
        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, string.IsNullOrEmpty(id));

        return View(model);
    }

    /// <summary>
    /// Saves a certificate.
    /// </summary>
    /// <param name="model">The fields.</param>
    /// <returns>A redirect to the list, or the editor with errors.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("certificates/edit/{id?}", "CertificationRecordsEdit")]
    public async Task<IActionResult> EditPost(CertificationRecordEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var record = string.IsNullOrEmpty(model.Id)
            ? new CertificationRecord { SubjectKind = SkillSubjectKind.User }
            : await _recordService.FindByIdAsync(model.Id);

        if (record is null)
        {
            return NotFound();
        }

        if (!string.IsNullOrEmpty(record.VerificationCode))
        {
            return await IssuedRecordRefusal();
        }

        model.HeldByWorker = record.SubjectKind == SkillSubjectKind.Staff;
        model.SubjectName = record.SubjectName;
        await FillAsync(model);
        await FillDocumentAsync(model, record);
        model.Editor = await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, string.IsNullOrEmpty(model.Id));

        if (record.SubjectKind == SkillSubjectKind.User)
        {
            var user = string.IsNullOrWhiteSpace(model.UserId) ? null : await _userManager.FindByIdAsync(model.UserId);

            if (user is null)
            {
                ModelState.AddModelError(nameof(model.UserId), S["Choose who holds the certificate."]);
            }
            else
            {
                record.SubjectId = model.UserId;
                record.SubjectName = await _displayNameProvider.GetAsync(user, HttpContext.RequestAborted);
            }
        }

        var newStatus = Enum.TryParse<CertificationStatus>(model.Status, out var parsed) ? parsed : CertificationStatus.Pending;

        if (newStatus == CertificationStatus.Valid && record.Status != CertificationStatus.Valid)
        {
            record.VerifiedBy = User.Identity?.Name;
            record.VerifiedUtc = _clock.UtcNow;
        }

        record.CertificationId = model.CertificationId;
        record.Number = model.Number;
        record.IssuedOn = model.IssuedOn;
        record.ExpiresOn = model.ExpiresOn;
        record.Status = newStatus;
        record.Notes = model.Notes;

        var previousDocumentId = record.DocumentId;
#pragma warning disable CS0618 // The media library path of an older copy is cleared once a private copy replaces it.
        var previousDocumentPath = record.DocumentPath;
#pragma warning restore CS0618
        string addedDocumentId = null;

        if (ModelState.IsValid)
        {
            // A new certificate gets its id now, so the copy is attached to it before it is saved and counts toward
            // the copy its certification may require.
            if (string.IsNullOrEmpty(record.ItemId))
            {
                record.ItemId = IdGenerator.GenerateId();
            }

            if (model.Document is { Length: > 0 } document)
            {
                addedDocumentId = await AttachDocumentAsync(document, record.ItemId);

                if (addedDocumentId is not null)
                {
                    record.DocumentId = addedDocumentId;
#pragma warning disable CS0618 // A private copy replaces the public one an older version kept.
                    record.DocumentPath = null;
#pragma warning restore CS0618
                }
            }
            else if (model.RemoveDocument)
            {
                record.DocumentId = null;
            }
        }

        if (ModelState.IsValid)
        {
            var result = await _recordService.SaveAsync(record, User.Identity?.Name, HttpContext.RequestAborted);

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        if (!ModelState.IsValid)
        {
            // The certificate wasn't saved: the new file goes, and the page shows the copy the certificate still has.
            if (addedDocumentId is not null)
            {
                await _attachmentService.DiscardUncommittedAsync(addedDocumentId, CancellationToken.None);
            }

            record.DocumentId = previousDocumentId;
#pragma warning disable CS0618 // The page keeps showing the older copy the certificate still names.
            record.DocumentPath = previousDocumentPath;
#pragma warning restore CS0618

            if (string.IsNullOrEmpty(model.Id))
            {
                record.ItemId = null;
            }

            await FillDocumentAsync(model, record);

            return View(model);
        }

        // The copy that was replaced or removed belongs to nothing any more.
        if (!string.IsNullOrEmpty(previousDocumentId) && previousDocumentId != record.DocumentId)
        {
            await _attachmentService.DeleteAsync(previousDocumentId, HttpContext.RequestAborted);
        }

        await _notifier.SuccessAsync(H["The certificate has been saved."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Marks a certificate as checked.
    /// </summary>
    /// <param name="id">The record id.</param>
    /// <param name="returnUrl">The local page to go back to, such as the queue; the list by default.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("certificates/verify/{id}", "CertificationRecordsVerify")]
    public async Task<IActionResult> Verify(string id, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var result = await _recordService.VerifyAsync(id, User.Identity?.Name, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The certificate is marked as checked."]);
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }

        return BackTo(returnUrl);
    }

    /// <summary>
    /// Shows the page that turns down a certificate waiting for a check, with the reason the holder is told.
    /// </summary>
    /// <param name="id">The record id.</param>
    /// <param name="returnUrl">The local page to go back to, such as the queue.</param>
    /// <returns>The page.</returns>
    [Admin("certificates/reject/{id}", "CertificationRecordsReject")]
    public async Task<IActionResult> Reject(string id, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var model = new CertificationRecordRejectViewModel { Id = id, ReturnUrl = returnUrl };

        return await RejectViewAsync(model);
    }

    /// <summary>
    /// Turns down a certificate waiting for a check and tells its holder why.
    /// </summary>
    /// <param name="model">The certificate and the reason.</param>
    /// <returns>A redirect back, or the page with errors.</returns>
    [HttpPost]
    [ActionName(nameof(Reject))]
    [Admin("certificates/reject/{id}", "CertificationRecordsReject")]
    public async Task<IActionResult> RejectPost(CertificationRecordRejectViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var result = await _recordService.RejectAsync(model.Id, User.Identity?.Name, model.Reason, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(nameof(model.Reason), error);
            }

            return await RejectViewAsync(model);
        }

        await _notifier.SuccessAsync(H["The certificate was not accepted. Its holder is told why."]);

        return BackTo(model.ReturnUrl);
    }

    /// <summary>
    /// Withdraws a certificate.
    /// </summary>
    /// <param name="id">The record id.</param>
    /// <param name="returnUrl">The local page to go back to; the list by default.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("certificates/revoke/{id}", "CertificationRecordsRevoke")]
    public async Task<IActionResult> Revoke(string id, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        var result = await _recordService.RevokeAsync(id, User.Identity?.Name, null, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The certificate has been withdrawn."]);
        }

        return BackTo(returnUrl);
    }

    /// <summary>
    /// Deletes a certificate.
    /// </summary>
    /// <param name="id">The record id.</param>
    /// <param name="returnUrl">The local page to go back to; the list by default.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("certificates/delete/{id}", "CertificationRecordsDelete")]
    public async Task<IActionResult> Delete(string id, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.AssignSkills))
        {
            return Forbid();
        }

        if ((await _recordService.FindByIdAsync(id, HttpContext.RequestAborted))?.VerificationCode is { Length: > 0 })
        {
            return await IssuedRecordRefusal();
        }

        if (await _recordService.DeleteAsync(id, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The certificate has been deleted."]);
        }

        return BackTo(returnUrl);
    }

    private async Task FillDocumentAsync(CertificationRecordEditViewModel model, CertificationRecord record)
    {
        var document = string.IsNullOrEmpty(record.DocumentId)
            ? null
            : await _attachmentService.FindAsync(record.DocumentId, HttpContext.RequestAborted);

        model.ExternalIssuer = record.ExternalIssuer;
        model.ExternalCode = record.ExternalCode;
        model.DocumentId = document?.ItemId;
        model.DocumentFileName = document?.FileName;
        model.DocumentUrl = document is null ? null : Url.Content($"~/attachments/{Uri.EscapeDataString(document.ItemId)}");
#pragma warning disable CS0618 // The media library path is only shown so the file can be attached again.
        model.LegacyDocumentPath = record.DocumentPath;
#pragma warning restore CS0618
    }

    // Stores a copy as a private attachment of the certificate, under the site's attachment policy. Returns the new
    // attachment's id, or null after adding why the file was refused to the model state.
    private async Task<string> AttachDocumentAsync(IFormFile file, string recordId)
    {
        var (attachmentId, errors) = await _documentUploader.AttachAsync(file, recordId, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

        foreach (var error in errors)
        {
            ModelState.AddModelError(nameof(CertificationRecordEditViewModel.Document), error);
        }

        return attachmentId;
    }

    private async Task<IActionResult> RejectViewAsync(CertificationRecordRejectViewModel model)
    {
        var record = await _recordService.FindByIdAsync(model.Id, HttpContext.RequestAborted);

        if (record is null)
        {
            return NotFound();
        }

        if (record.Status != CertificationStatus.Pending)
        {
            await _notifier.WarningAsync(H["Only a certificate waiting for a check can be rejected."]);

            return BackTo(model.ReturnUrl);
        }

        model.Record = record;
        model.CertificationName = string.IsNullOrEmpty(record.CertificationId)
            ? null
            : (await _certificationManager.FindByIdAsync(record.CertificationId))?.Name;
        model.DocumentUrl = string.IsNullOrEmpty(record.DocumentId)
            ? null
            : Url.Content($"~/attachments/{Uri.EscapeDataString(record.DocumentId)}");

        return View(nameof(Reject), model);
    }

    // Back to the page the action was taken from (the queue, say) when it is a page of this site, else to the list.
    private IActionResult BackTo(string returnUrl)
    {
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? (IActionResult)this.LocalRedirect(returnUrl, true)
            : RedirectToAction(nameof(Index));
    }

    private async Task FillAsync(CertificationRecordEditViewModel model)
    {
        model.CertificationOptions = await CertificationOptionsAsync(model.CertificationId);

        // A certificate is turned down only from the Reject page, which takes the reason its holder is told.
        model.StatusOptions = StatusOptions(model.Status)
            .Where(option => option.Value != nameof(CertificationStatus.Rejected) || option.Selected)
            .ToList();
    }

    private async Task<IList<SelectListItem>> CertificationOptionsAsync(string selected)
    {
        return (await _certificationManager.GetEnabledAsync(HttpContext.RequestAborted))
            .Select(certification => new SelectListItem(certification.Name, certification.ItemId, certification.ItemId == selected))
            .ToList();
    }

    private IList<SelectListItem> StatusOptions(string selected)
    {
        return
        [
            new SelectListItem(S["Pending check"], nameof(CertificationStatus.Pending), selected == nameof(CertificationStatus.Pending)),
            new SelectListItem(S["Valid"], nameof(CertificationStatus.Valid), selected == nameof(CertificationStatus.Valid)),
            new SelectListItem(S["Expired"], nameof(CertificationStatus.Expired), selected == nameof(CertificationStatus.Expired)),
            new SelectListItem(S["Withdrawn"], nameof(CertificationStatus.Revoked), selected == nameof(CertificationStatus.Revoked)),
            new SelectListItem(S["Not accepted"], nameof(CertificationStatus.Rejected), selected == nameof(CertificationStatus.Rejected)),
        ];
    }

    private async Task<DateOnly> TodayAsync(ISiteService siteService)
    {
        var site = await siteService.GetSiteSettingsAsync();
        var zone = _clock.GetTimeZone(site.TimeZoneId);

        return DateOnly.FromDateTime(_clock.ConvertToTimeZone(_clock.UtcNow, zone).DateTime);
    }

    // A certificate the site issued is proved on its verification page and may be relied on elsewhere: it is revoked,
    // never edited or deleted.
    private async Task<IActionResult> IssuedRecordRefusal()
    {
        await _notifier.WarningAsync(H["A certificate the site issued cannot be edited or deleted. Withdraw it instead."]);

        return RedirectToAction(nameof(Index));
    }
}
