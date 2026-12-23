using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Edits who a client that signs in with the MCP server's settings key acts as: a visitor, the default, or a role the
/// editor may choose.
/// </summary>
public sealed class McpServerKeyIdentityDisplayDriver : SiteDisplayDriver<McpServerSettings>
{
    /// <summary>
    /// The kind the key and the authentication type are remembered under while the page is saved.
    /// </summary>
    internal const string KeyWorkKind = "McpServerKey";

    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<McpServerKeyIdentityDisplayDriver>("Authentication");

    private readonly AIServiceIdentityRoles _roles;
    private readonly AIServiceIdentityWorkSnapshots _snapshots;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    internal readonly IStringLocalizer S;

    /// <inheritdoc/>
    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerKeyIdentityDisplayDriver"/> class.
    /// </summary>
    /// <param name="roles">Decides which roles the editor may choose.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="optionsUpdateNotifier">Refreshes the MCP server options after a save.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpServerKeyIdentityDisplayDriver(
        AIServiceIdentityRoles roles,
        AIServiceIdentityWorkSnapshots snapshots,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<McpServerKeyIdentityDisplayDriver> stringLocalizer)
    {
        _roles = roles;
        _snapshots = snapshots;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ISite site, McpServerSettings settings, BuildEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        return Initialize<AIServiceIdentityRoleViewModel>("AIServiceIdentityRole_Edit", model => AIServiceIdentityRoleEditors.InitializeAsync(
            model,
            _roles,
            user,
            settings.KeyRoleName,
            S["The settings key acts as"],
            S["With API key authentication, a client that sends the key set here acts as a visitor unless you choose a role: the key lets it in, and the role decides what it may do. Give the role only the permissions the clients need. You can choose only a role whose every permission you hold; the Administrator role is never offered."],
            S["Visitor (default)"]))
            .Location(l => l.Zone("Content", "10.05").Card(_authenticationSource, "10"))
            .OnGroup(SettingsGroupId);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, McpServerSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        var keyChanged = _snapshots.HasChanged(site, GetKeyWork(settings), KeyWorkKind);
        var savedRole = settings.KeyRoleName;
        settings.KeyRoleName = await AIServiceIdentityRoleEditors.UpdateAsync(context.Updater, Prefix, _roles, user, settings.KeyRoleName, S, keyChanged);

        await AIToolAccessSettingsChanges.RecordAsync(
            _httpContextAccessor,
            AIToolAccessSettingsChanges.SettingsResourceType,
            "McpServer",
            "MCP server",
            AIToolAccessSettingsChanges.Build(("key role", AIToolAccessSnapshots.ForValue(savedRole))),
            AIToolAccessSettingsChanges.Build(("key role", AIToolAccessSnapshots.ForValue(settings.KeyRoleName))),
            context.Updater.ModelState);

        _optionsUpdateNotifier.RequestUpdate<McpServerOptions>();

        return await EditAsync(site, settings, context);
    }

    /// <summary>
    /// Gets what lets a client in as the key's role: the authentication type and the key.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>A text that changes when either changes.</returns>
    internal static string GetKeyWork(McpServerSettings settings)
        => settings is null ? string.Empty : $"{settings.AuthenticationType}|{McpServerApiKeys.GetHash(settings)}|{settings.ApiKeySecretName}";
}
