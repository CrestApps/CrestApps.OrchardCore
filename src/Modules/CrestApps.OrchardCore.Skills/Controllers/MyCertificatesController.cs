using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Skills.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Skills.Controllers;

/// <summary>
/// The signed-in person's own certificates: the certifications required of them and where they stand, where each
/// certificate stands (waiting for a check, valid, not accepted and why, expired), and the form that adds one, with a
/// private copy, for someone who records certificates to check.
/// </summary>
[Authorize]
public sealed class MyCertificatesController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ICertificationRecordService _recordService;
    private readonly ICertificationManager _certificationManager;
    private readonly CertificateHolderUsers _holders;
    private readonly CertificateDocumentUploader _documentUploader;
    private readonly IAttachmentService _attachmentService;
    private readonly UserManager<IUser> _userManager;
    private readonly IDisplayNameProvider _displayNameProvider;
    private readonly INotifier _notifier;
    private readonly ICertificationComplianceService _compliance;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyCertificatesController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="recordService">The certificate service.</param>
    /// <param name="certificationManager">The certification manager.</param>
    /// <param name="holders">Names the subjects a user holds certificates under.</param>
    /// <param name="documentUploader">Attaches the copies of certificates.</param>
    /// <param name="attachmentService">The attachment service.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="displayNameProvider">The display name provider.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="compliance">The compliance service, for the certifications required of the person.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyCertificatesController(
        IAuthorizationService authorizationService,
        ICertificationRecordService recordService,
        ICertificationManager certificationManager,
        CertificateHolderUsers holders,
        CertificateDocumentUploader documentUploader,
        IAttachmentService attachmentService,
        UserManager<IUser> userManager,
        IDisplayNameProvider displayNameProvider,
        INotifier notifier,
        ICertificationComplianceService compliance,
        IHtmlLocalizer<MyCertificatesController> htmlLocalizer,
        IStringLocalizer<MyCertificatesController> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _recordService = recordService;
        _certificationManager = certificationManager;
        _holders = holders;
        _documentUploader = documentUploader;
        _attachmentService = attachmentService;
        _userManager = userManager;
        _displayNameProvider = displayNameProvider;
        _notifier = notifier;
        _compliance = compliance;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the person's certificates and, when they may, the form that adds one.
    /// </summary>
    /// <returns>The page.</returns>
    [HttpGet("skills/certificates")]
    public async Task<IActionResult> Index()
    {
        var model = new MyCertificatesViewModel();

        await FillAsync(model);

        return View(model);
    }

    /// <summary>
    /// Adds a certificate of the signed-in person, waiting for a check, with its copy.
    /// </summary>
    /// <param name="model">The certificate.</param>
    /// <returns>A redirect to the page, or the page with errors.</returns>
    [HttpPost("skills/certificates")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(MyCertificatesViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.SubmitOwnCertificates))
        {
            return Forbid();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = string.IsNullOrEmpty(userId) ? null : await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Forbid();
        }

        var form = model.Form ?? new MyCertificateForm();
        var certification = string.IsNullOrEmpty(form.CertificationId)
            ? null
            : await _certificationManager.FindByIdAsync(form.CertificationId);

        // Only a certification offered on the page: a disabled one takes no new certificates.
        if (certification is null || !certification.Enabled)
        {
            ModelState.AddModelError("Form.CertificationId", S["Choose a certification."]);
        }

        if (form.Document is not { Length: > 0 })
        {
            ModelState.AddModelError("Form.Document", S["Add a scan or photo of the certificate, so it can be checked."]);
        }

        var record = new CertificationRecord
        {
            ItemId = IdGenerator.GenerateId(),
            SubjectKind = SkillSubjectKind.User,
            SubjectId = userId,
            SubjectName = await _displayNameProvider.GetAsync(user, HttpContext.RequestAborted),
            CertificationId = form.CertificationId,
            Number = form.Number,
            IssuedOn = form.IssuedOn,
            ExpiresOn = form.ExpiresOn,
            Status = CertificationStatus.Pending,
            SubmittedByHolder = true,
        };

        string documentId = null;

        if (ModelState.IsValid)
        {
            // The copy is attached to the certificate's id before it is saved, so the certificate owns it from the start.
            (documentId, var errors) = await _documentUploader.AttachAsync(form.Document, record.ItemId, userId, HttpContext.RequestAborted);

            foreach (var error in errors)
            {
                ModelState.AddModelError("Form.Document", error);
            }

            record.DocumentId = documentId;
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
            if (documentId is not null)
            {
                await _attachmentService.DiscardUncommittedAsync(documentId, CancellationToken.None);
            }

            await FillAsync(model);

            return View(nameof(Index), model);
        }

        await _notifier.SuccessAsync(H["Your certificate was added. It counts once it is checked; you are told when it is."]);

        return RedirectToAction(nameof(Index));
    }

    private async Task FillAsync(MyCertificatesViewModel model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var records = new Dictionary<string, CertificationRecord>(StringComparer.Ordinal);

        foreach (var subject in await _holders.GetSubjectsAsync(userId, HttpContext.RequestAborted))
        {
            foreach (var record in await _recordService.GetForSubjectAsync(subject, HttpContext.RequestAborted))
            {
                records.TryAdd(record.ItemId, record);
            }
        }

        var certifications = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var record in records.Values
            .OrderBy(record => record.Status == CertificationStatus.Pending ? 0 : 1)
            .ThenByDescending(record => record.ExpiresOn ?? DateOnly.MaxValue)
            .ThenByDescending(record => record.CreatedUtc))
        {
            if (!string.IsNullOrEmpty(record.CertificationId) && !certifications.ContainsKey(record.CertificationId))
            {
                certifications[record.CertificationId] = (await _certificationManager.FindByIdAsync(record.CertificationId))?.Name;
            }

            model.Entries.Add(new MyCertificateEntry
            {
                Record = record,
                CertificationName = string.IsNullOrEmpty(record.CertificationId) ? null : certifications[record.CertificationId],
                DocumentUrl = string.IsNullOrEmpty(record.DocumentId) ? null : Url.Content($"~/attachments/{Uri.EscapeDataString(record.DocumentId)}"),
            });
        }

        model.Requirements = (await _compliance.CheckAsync(userId, HttpContext.RequestAborted)).Standings
            .OrderByDescending(standing => standing.State)
            .ThenBy(standing => standing.Requirement.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        model.CanSubmit = await _authorizationService.AuthorizeAsync(User, SkillsPermissions.SubmitOwnCertificates);

        if (model.CanSubmit)
        {
            model.CertificationOptions = (await _certificationManager.GetEnabledAsync(HttpContext.RequestAborted))
                .OrderBy(certification => certification.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(certification => new SelectListItem(certification.Name, certification.ItemId, certification.ItemId == model.Form?.CertificationId))
                .ToList();
        }
    }
}
