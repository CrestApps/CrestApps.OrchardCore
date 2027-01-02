using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

/// <summary>
/// Invites the first administrator of a child tenant from its parent.
/// </summary>
[Admin]
[Feature(TenantHierarchyConstants.Features.Parent)]
public sealed class ChildAdministratorsController : Controller
{
    private readonly ChildTenantAdministratorService _administrators;
    private readonly ITenantHierarchyBroker _broker;
    private readonly HierarchyLabelsProvider _labelsProvider;
    private readonly IAuthorizationService _authorizationService;
    private readonly ShellSettings _shellSettings;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildAdministratorsController"/> class.
    /// </summary>
    /// <param name="administrators">Invites administrators.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="labelsProvider">The words the screens use.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="shellSettings">The settings of the parent.</param>
    /// <param name="localClock">Gives times in the time zone of the reader.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public ChildAdministratorsController(
        ChildTenantAdministratorService administrators,
        ITenantHierarchyBroker broker,
        HierarchyLabelsProvider labelsProvider,
        IAuthorizationService authorizationService,
        ShellSettings shellSettings,
        ILocalClock localClock,
        IClock clock,
        INotifier notifier,
        IHtmlLocalizer<ChildAdministratorsController> htmlLocalizer)
    {
        _administrators = administrators;
        _broker = broker;
        _labelsProvider = labelsProvider;
        _authorizationService = authorizationService;
        _shellSettings = shellSettings;
        _localClock = localClock;
        _clock = clock;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows who the first administrator of a child tenant is, and the form that invites them.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    [HttpGet]
    [Admin("children/{id}/administrator", "TenantHierarchyChildrenAdministrator")]
    public async Task<IActionResult> Index(string id)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var info = await _broker.GetChildAsync(id);

        return info is null || info.State == ChildTenantRuntimeState.ChangedByPlatform
            ? NotFound()
            : View(await BuildAsync(info, new ChildAdministratorViewModel { Name = info.Entry.Administrator?.Name, Email = info.Entry.Administrator?.Email }));
    }

    /// <summary>
    /// Sends an invitation. An earlier link stops working.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="model">The person.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [Admin("children/{id}/administrator", "TenantHierarchyChildrenAdministrator")]
    public async Task<IActionResult> IndexPost(string id, ChildAdministratorViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var result = await _administrators.InviteAsync(id, new ChildAdministratorRequest(model.Email, model.Name), again: true, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The invitation was sent to {0}.", model.Email]);

            return RedirectToAction(nameof(Index), new { id });
        }

        var info = await _broker.GetChildAsync(id);

        if (info is null || info.State == ChildTenantRuntimeState.ChangedByPlatform)
        {
            return NotFound();
        }

        ModelState.AddModelError(nameof(model.Email), result.Error);

        return View(await BuildAsync(info, model));
    }

    private async Task<bool> CanManageAsync()
        => _shellSettings.IsParentTenant() && await _authorizationService.AuthorizeAsync(User, TenantHierarchyPermissions.ManageChildTenants);

    private async Task<ChildAdministratorViewModel> BuildAsync(ChildTenantInfo info, ChildAdministratorViewModel model)
    {
        model.Info = info;
        model.Labels = _labelsProvider.GetLabels();
        model.CanSend = _administrators.CanSend;

        if (info.Entry.Administrator is { } administrator)
        {
            model.IsExpired = administrator.AcceptedUtc is null && administrator.ExpiresUtc <= _clock.UtcNow;
            model.InvitedLocal = await ToLocalAsync(administrator.InvitedUtc);
            model.ExpiresLocal = await ToLocalAsync(administrator.ExpiresUtc);
            model.AcceptedLocal = administrator.AcceptedUtc is { } accepted ? await ToLocalAsync(accepted) : null;
        }

        return model;
    }

    private async Task<DateTime> ToLocalAsync(DateTime utc)
        => (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(utc, DateTimeKind.Utc))).DateTime;
}
