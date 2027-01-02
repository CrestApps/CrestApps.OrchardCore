using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using CrestApps.OrchardCore.TenantHierarchy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.SiteBackups.Controllers;

/// <summary>
/// Shows the backups of a child tenant, takes one and removes one.
/// </summary>
[Admin]
[Feature(SiteBackupsConstants.Feature)]
public sealed class SiteBackupsController : Controller
{
    private readonly ISiteBackupService _service;
    private readonly ISiteBackupSubjects _subjects;
    private readonly SiteBackupWorker _worker;
    private readonly SiteBackupText _text;
    private readonly ShellSettings _shellSettings;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupsController"/> class.
    /// </summary>
    /// <param name="service">Takes, lists and removes backups.</param>
    /// <param name="subjects">The sites.</param>
    /// <param name="worker">Takes the backups that wait.</param>
    /// <param name="text">Says why a backup failed.</param>
    /// <param name="shellSettings">The settings of this tenant.</param>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteBackupsController(
        ISiteBackupService service,
        ISiteBackupSubjects subjects,
        SiteBackupWorker worker,
        SiteBackupText text,
        ShellSettings shellSettings,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<SiteBackupsController> htmlLocalizer,
        IStringLocalizer<SiteBackupsController> stringLocalizer)
    {
        _service = service;
        _subjects = subjects;
        _worker = worker;
        _text = text;
        _shellSettings = shellSettings;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the backups of a site, the newest first.
    /// </summary>
    /// <param name="id">The identifier of the site.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("children/{id}/backups", "SiteBackups")]
    public async Task<IActionResult> Index(
        string id,
        PagerParameters pagerParameters,
        bool catchUpFailed,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] ISiteRestoreService restoreService,
        [FromServices] SiteRestorePages restorePages)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _subjects.FindAsync(id, HttpContext.RequestAborted) is not { } subject)
        {
            return NotFound();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (backups, count) = await _service.PageAsync(id, pager.Page, pager.PageSize, HttpContext.RequestAborted);
        var label = _shellSettings.GetParentPolicy().Labels?.Children;
        var problem = await _service.CheckAsync(HttpContext.RequestAborted);
        var plan = SiteBackupPlan.For(await _siteService.GetSettingsAsync<SiteBackupSettings>(), subject);
        var states = await _service.GetStatesAsync([id], HttpContext.RequestAborted);

        return View(new SiteBackupsViewModel
        {
            SiteId = subject.SiteId,
            SiteName = subject.Name,
            SitesLabel = string.IsNullOrWhiteSpace(label) ? S["Child tenants"].Value : label,
            Problem = problem is null ? null : _text.Describe(problem).Value,
            Schedule = _text.DescribeSchedule(plan).Value,
            Kept = _text.DescribeRetention(plan.Retention),
            IsFromPlan = subject.EveryHours is not null || subject.KeepDays is not null,
            IsOpen = states.GetValueOrDefault(id)?.Open is not null,
            Restore = await restorePages.DescribeAsync(id, catchUpFailed, HttpContext.RequestAborted),
            HasMoments = await restoreService.GetMomentsAsync(id, HttpContext.RequestAborted) is not null,
            List = new AdminListContext<SiteBackupRow>
            {
                Source = [.. backups.Select(backup => new SiteBackupRow(backup, backup.Error is null ? null : _text.Describe(backup.Error).Value))],
                Pager = await shapeFactory.PagerAsync(pager, count),
            },
        });
    }

    /// <summary>
    /// Says whether a backup of a site waits or is being taken, for the page that waits for its end.
    /// </summary>
    /// <param name="id">The identifier of the site.</param>
    /// <returns>The state.</returns>
    [HttpGet]
    [Admin("children/{id}/backups/status", "SiteBackupsStatus")]
    public async Task<IActionResult> Status(string id, [FromServices] SiteRestorePages restorePages)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var restore = await restorePages.DescribeAsync(id, hasCatchUpFailed: false, HttpContext.RequestAborted);

        return Json(new
        {
            isOpen = restore.Open is not null || (await _service.GetStatesAsync([id], HttpContext.RequestAborted)).GetValueOrDefault(id)?.Open is not null,
            progress = restore.Progress,
        });
    }

    /// <summary>
    /// Takes a backup of a site in the background.
    /// </summary>
    /// <param name="id">The identifier of the site.</param>
    /// <returns>The page of the site's backups.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("children/{id}/backups/create", "SiteBackupsCreate")]
    public async Task<IActionResult> Create(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _subjects.FindAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        if (await _service.CheckAsync(HttpContext.RequestAborted) is { } problem)
        {
            await _notifier.ErrorAsync(H["No backup was taken. {0}", _text.Describe(problem).Value]);

            return RedirectToAction(nameof(Index), new { id });
        }

        if (await _service.RequestAsync(id, SiteBackupReason.Requested, User.Identity?.Name, HttpContext.RequestAborted) is not { } backup)
        {
            await _notifier.WarningAsync(H["The backups of this site are being changed right now. Try again in a moment."]);

            return RedirectToAction(nameof(Index), new { id });
        }

        _worker.StartAfterScope();
        await _notifier.SuccessAsync(H["The backup of {0} has begun. This page shows when it is done, and you can leave it meanwhile.", backup.SiteName]);

        return RedirectToAction(nameof(Index), new { id });
    }

    /// <summary>
    /// Removes a backup.
    /// </summary>
    /// <param name="id">The identifier of the site.</param>
    /// <param name="backupId">The identifier of the backup.</param>
    /// <returns>The page of the site's backups.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("children/{id}/backups/{backupId}/remove", "SiteBackupsRemove")]
    public async Task<IActionResult> Remove(string id, string backupId)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        // Only a backup of this site, which has to be a site of this tenant.
        if (await _subjects.FindAsync(id, HttpContext.RequestAborted) is null ||
            await _service.FindAsync(backupId, HttpContext.RequestAborted) is not { } backup ||
            backup.SiteId != id)
        {
            return NotFound();
        }

        try
        {
            if (await _service.RemoveAsync(backupId, HttpContext.RequestAborted))
            {
                await _notifier.SuccessAsync(H["The backup was removed."]);
            }
            else
            {
                await _notifier.WarningAsync(H["The backup is being changed right now. Try again in a moment."]);
            }
        }
        catch (SiteBackupException exception)
        {
            await _notifier.ErrorAsync(H["The backup couldn't be removed. {0}", _text.Describe(exception.Error).Value]);
        }

        return RedirectToAction(nameof(Index), new { id });
    }

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, SiteBackupsPermissions.ManageSiteBackups);
}
