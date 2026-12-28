using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.A2A.Drivers;

/// <summary>
/// Edits who a client that signs in with the A2A host's settings key acts as: a visitor, the default, or a role the
/// editor may choose.
/// </summary>
public sealed class A2AHostKeyIdentityDisplayDriver : SiteDisplayDriver<A2AHostSettings>
{
    private static readonly LocalizationSource _hostSource = LocalizationSource.Create<A2AHostKeyIdentityDisplayDriver>("A2A host");

    private readonly AIServiceIdentityRoles _roles;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <inheritdoc/>
    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AHostKeyIdentityDisplayDriver"/> class.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public A2AHostKeyIdentityDisplayDriver(
        AIServiceIdentityRoles roles,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<A2AHostKeyIdentityDisplayDriver> stringLocalizer)
    {
        _roles = roles;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ISite site, A2AHostSettings settings, BuildEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, A2APermissions.ManageA2AHostSettings))
        {
            return null;
        }

        return Initialize<AIServiceIdentityRoleViewModel>("AIServiceIdentityRole_Edit", model => AIServiceIdentityRoleEditors.InitializeAsync(
            model,
            _roles,
            user,
            settings.KeyRoleName,
            S["The settings key acts as"],
            S["With API key authentication, a client that sends the A2A host's configured key acts as a visitor unless you choose a role: the key lets it in, and the role decides what it may do. You can choose only a role whose every permission you hold; the Administrator role is never offered."],
            S["Visitor (default)"]))
            .Location(l => l.Zone("Content", "11.5").Card(_hostSource, "40"))
            .OnGroup(SettingsGroupId);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, A2AHostSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, A2APermissions.ManageA2AHostSettings))
        {
            return null;
        }

        var savedRole = settings.KeyRoleName;
        settings.KeyRoleName = await AIServiceIdentityRoleEditors.UpdateAsync(context.Updater, Prefix, _roles, user, settings.KeyRoleName, S);

        await AIToolAccessSettingsChanges.RecordAsync(
            _httpContextAccessor,
            AIToolAccessSettingsChanges.SettingsResourceType,
            "A2AHost",
            "A2A host",
            AIToolAccessSettingsChanges.Build(("key role", AIToolAccessSnapshots.ForValue(savedRole))),
            AIToolAccessSettingsChanges.Build(("key role", AIToolAccessSnapshots.ForValue(settings.KeyRoleName))),
            context.Updater.ModelState);

        return await EditAsync(site, settings, context);
    }
}
