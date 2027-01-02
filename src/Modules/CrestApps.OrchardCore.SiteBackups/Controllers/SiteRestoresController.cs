using System.Globalization;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Controllers;

/// <summary>
/// Restores a site, lets it work again, and removes what it was before.
/// </summary>
[Admin]
[Feature(SiteBackupsConstants.Feature)]
public sealed class SiteRestoresController : Controller
{
    private const string BackupsController = "SiteBackups";

    private readonly ISiteRestoreService _service;
    private readonly ISiteRestoreTarget _target;
    private readonly ISiteBackupService _backups;
    private readonly ISiteBackupSubjects _subjects;
    private readonly SiteBackupWorker _worker;
    private readonly SiteRestoreAudit _audit;
    private readonly ShellSettings _shellSettings;
    private readonly ILocalClock _localClock;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestoresController"/> class.
    /// </summary>
    /// <param name="service">The restores.</param>
    /// <param name="target">Lets a restored site work again.</param>
    /// <param name="backups">The backups.</param>
    /// <param name="subjects">The sites.</param>
    /// <param name="worker">Does the restores that were asked for.</param>
    /// <param name="audit">Records what was done.</param>
    /// <param name="shellSettings">The parent tenant.</param>
    /// <param name="localClock">Converts the moment a person enters.</param>
    /// <param name="authorizationService">Checks the permission.</param>
    /// <param name="notifier">Tells the user what happened.</param>
    /// <param name="htmlLocalizer">Translates the messages.</param>
    /// <param name="stringLocalizer">Translates the texts.</param>
    public SiteRestoresController(
        ISiteRestoreService service,
        ISiteRestoreTarget target,
        ISiteBackupService backups,
        ISiteBackupSubjects subjects,
        SiteBackupWorker worker,
        SiteRestoreAudit audit,
        ShellSettings shellSettings,
        ILocalClock localClock,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<SiteRestoresController> htmlLocalizer,
        IStringLocalizer<SiteRestoresController> stringLocalizer)
    {
        _service = service;
        _target = target;
        _backups = backups;
        _subjects = subjects;
        _worker = worker;
        _audit = audit;
        _shellSettings = shellSettings;
        _localClock = localClock;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Asks whether the site is restored to a backup, to what it was before, or to a moment.
    /// </summary>
    /// <param name="id">The site.</param>
    /// <param name="model">The backup or the copy.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("children/{id}/backups/restore", "SiteRestoresCreate")]
    public async Task<IActionResult> Create(string id, SiteRestoreViewModel model)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        ModelState.Clear();

        return await FillAsync(id, model) ? View(model) : NotFound();
    }

    /// <summary>
    /// Restores the site.
    /// </summary>
    /// <param name="id">The site.</param>
    /// <param name="model">What it is restored to.</param>
    /// <returns>The page of its backups, or this page with what is wrong.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(Create))]
    [Admin("children/{id}/backups/restore", "SiteRestoresCreate")]
    public async Task<IActionResult> CreatePost(string id, SiteRestoreViewModel model)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (!await FillAsync(id, model))
        {
            return NotFound();
        }

        var momentUtc = model.PointUtc;

        if (model.Kind == SiteRestoreKind.Moment)
        {
            momentUtc = model.Moment is { } moment ? await _localClock.ToUtcLenientAsync(moment) : null;

            if (momentUtc is null || momentUtc < model.Range.FromUtc || momentUtc > model.Range.ToUtc)
            {
                ModelState.AddModelError(nameof(model.Moment), S["Enter a moment between the two that are shown."]);
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var restore = await _service.RequestAsync(new SiteRestoreRequest
        {
            SiteId = id,
            Kind = model.Kind,
            BackupId = model.BackupId,
            PlaceId = model.PlaceId,
            MomentUtc = model.Kind == SiteRestoreKind.Moment ? momentUtc : null,
            RequestedBy = User.Identity?.Name,
        }, HttpContext.RequestAborted);

        if (restore is null)
        {
            await _notifier.WarningAsync(H["The site wasn't restored, because something else is being done with its backups right now. Try again in a few minutes."]);

            return BackToList(id);
        }

        await _audit.RecordAsync(HierarchyAuditEventNames.RestoreRequested, model.Site, momentUtc?.ToString("u", CultureInfo.InvariantCulture));
        _worker.StartAfterScope();
        await _notifier.SuccessAsync(H["The restore of {0} has begun. This page shows how far it is, and you can leave it meanwhile.", model.Site.Name]);

        return BackToList(id);
    }

    /// <summary>
    /// Lets a restored site work by itself again.
    /// </summary>
    /// <param name="id">The site.</param>
    /// <param name="skipCatchUp">Whether it starts although it may not know what happened.</param>
    /// <returns>The page of its backups.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("children/{id}/backups/release", "SiteRestoresRelease")]
    public async Task<IActionResult> Release(string id, bool skipCatchUp = false)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _subjects.FindAsync(id, HttpContext.RequestAborted) is not { } site)
        {
            return NotFound();
        }

        // It goes on when the browser is closed, as half of it is no use.
        if (await _target.ReleaseAsync(id, skipCatchUp, CancellationToken.None) is { } problem)
        {
            await _notifier.ErrorAsync(H["{0}", problem]);

            return RedirectToAction("Index", BackupsController, new { id, catchUpFailed = true });
        }

        await _audit.RecordAsync(HierarchyAuditEventNames.WorkReleased, site, details: null);
        await _notifier.SuccessAsync(H["{0} sends e-mails and does its other automatic work again.", site.Name]);

        return BackToList(id);
    }

    /// <summary>
    /// Removes what a site was before it was restored.
    /// </summary>
    /// <param name="id">The site.</param>
    /// <param name="placeId">The copy.</param>
    /// <returns>The page of its backups.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("children/{id}/backups/kept/{placeId}/remove", "SiteRestoresRemoveKept")]
    public async Task<IActionResult> RemoveKept(string id, string placeId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _subjects.FindAsync(id, HttpContext.RequestAborted) is not { } site ||
            await _target.GetStateAsync(id, HttpContext.RequestAborted) is not { } state ||
            !state.Kept.Any(kept => kept.PlaceId == placeId))
        {
            return NotFound();
        }

        if (await _target.RemoveKeptAsync(id, placeId, CancellationToken.None) is { } problem)
        {
            await _notifier.ErrorAsync(H["{0}", problem]);
        }
        else
        {
            await _audit.RecordAsync(HierarchyAuditEventNames.KeptCopyRemoved, site, details: null);
            await _notifier.SuccessAsync(H["The copy was removed."]);
        }

        return BackToList(id);
    }

    private async Task<bool> FillAsync(string id, SiteRestoreViewModel model)
    {
        if (await _subjects.FindAsync(id, HttpContext.RequestAborted) is not { } site)
        {
            return false;
        }

        var label = _shellSettings.GetParentPolicy().Labels?.Children;
        model.Site = site;
        model.SitesLabel = string.IsNullOrWhiteSpace(label) ? S["Child tenants"].Value : label;

        if (!string.IsNullOrEmpty(model.BackupId))
        {
            model.Kind = SiteRestoreKind.Backup;
            model.PointUtc = await _backups.FindAsync(model.BackupId, HttpContext.RequestAborted) is { IsComplete: true } backup && backup.SiteId == id ? backup.TakenUtc : null;

            return model.PointUtc is not null;
        }

        if (!string.IsNullOrEmpty(model.PlaceId))
        {
            model.Kind = SiteRestoreKind.Previous;
            model.PointUtc = (await _target.GetStateAsync(id, HttpContext.RequestAborted))?.Kept.FirstOrDefault(kept => kept.PlaceId == model.PlaceId)?.SinceUtc;

            return model.PointUtc is not null;
        }

        model.Kind = SiteRestoreKind.Moment;
        model.Range = await _service.GetMomentsAsync(id, HttpContext.RequestAborted);

        return model.Range is not null;
    }

    private RedirectToActionResult BackToList(string id)
        => RedirectToAction("Index", BackupsController, new { id });

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, SiteBackupsPermissions.ManageSiteBackups);
}
