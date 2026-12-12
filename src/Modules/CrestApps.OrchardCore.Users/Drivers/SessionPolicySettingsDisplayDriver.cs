using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Users.Drivers;

/// <summary>
/// Settings > Security > Session Policy: the idle and absolute session limits, and the permissions and roles whose
/// holders must sign in with two factors.
/// </summary>
internal sealed class SessionPolicySettingsDisplayDriver : SiteDisplayDriver<SessionPolicySettings>
{
    /// <summary>
    /// The settings group.
    /// </summary>
    public const string GroupId = "sessionPolicy";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IPermissionProvider> _permissionProviders;
    private readonly IRoleService _roleService;

    internal readonly IStringLocalizer S;

    public SessionPolicySettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IEnumerable<IPermissionProvider> permissionProviders,
        IRoleService roleService,
        IStringLocalizer<SessionPolicySettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _permissionProviders = permissionProviders;
        _roleService = roleService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => GroupId;

    public override IDisplayResult Edit(ISite site, SessionPolicySettings settings, BuildEditorContext context)
        => Combine(
            Initialize<SessionPolicySettingsViewModel>("SessionPolicySettings_Edit", model =>
            {
                model.IdleMinutes = settings.IdleMinutes;
                model.AbsoluteHours = settings.AbsoluteHours;
            })
                .Location(l => l.Zone("Content", "1").Card(S["Sessions"], "10"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId),
            Initialize<SessionPolicySettingsViewModel>("SessionPolicyTwoFactor_Edit", async model =>
            {
                var permissions = new Dictionary<string, SelectListItem>(StringComparer.Ordinal);
                var chosen = (settings.TwoFactorPermissions ?? []).ToHashSet(StringComparer.Ordinal);

                foreach (var provider in _permissionProviders)
                {
                    foreach (var permission in await provider.GetPermissionsAsync())
                    {
                        permissions.TryAdd(permission.Name, new SelectListItem($"{permission.Name}: {permission.Description}", permission.Name, chosen.Contains(permission.Name)));
                    }
                }

                // A chosen permission of a feature that is off stays chosen.
                foreach (var name in chosen.Where(name => !permissions.ContainsKey(name)))
                {
                    permissions[name] = new SelectListItem(name, name, true);
                }

                var roles = (await _roleService.GetRoleNamesAsync())
                    .Order(StringComparer.CurrentCultureIgnoreCase)
                    .Select(role => new SelectListItem(role, role, settings.TwoFactorRoles?.Contains(role, StringComparer.OrdinalIgnoreCase) == true))
                    .ToList();

                model.Permissions = [.. permissions.Values.OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase)];
                model.Roles = roles;
            })
                .Location(l => l.Zone("Content", "2").Card(S["Two-Factor Sign-In"], "20"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId));

    public override async Task<IDisplayResult> UpdateAsync(ISite site, SessionPolicySettings settings, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var model = new SessionPolicySettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.IdleMinutes is < 0 or > SessionPolicySettings.MaxIdleMinutes)
        {
            context.Updater.ModelState.AddModelError($"{Prefix}.{nameof(model.IdleMinutes)}", S["Enter from 0 to {0} minutes.", SessionPolicySettings.MaxIdleMinutes]);
        }

        if (model.AbsoluteHours is < 0 or > SessionPolicySettings.MaxAbsoluteHours)
        {
            context.Updater.ModelState.AddModelError($"{Prefix}.{nameof(model.AbsoluteHours)}", S["Enter from 0 to {0} hours.", SessionPolicySettings.MaxAbsoluteHours]);
        }

        if (!context.Updater.ModelState.IsValid)
        {
            return Edit(site, settings, context);
        }

        settings.IdleMinutes = model.IdleMinutes;
        settings.AbsoluteHours = model.AbsoluteHours;
        settings.TwoFactorPermissions = [.. (model.TwoFactorPermissions ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal)];
        settings.TwoFactorRoles = [.. (model.TwoFactorRoles ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)];

        return Edit(site, settings, context);
    }

    private Task<bool> CanManageAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, UserPermissions.ManageSessionPolicy);
}
