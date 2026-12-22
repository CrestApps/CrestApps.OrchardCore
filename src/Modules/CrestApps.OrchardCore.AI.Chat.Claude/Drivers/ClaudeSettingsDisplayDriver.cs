using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Claude.Services;
using CrestApps.OrchardCore.AI.Chat.Claude.Services;
using CrestApps.OrchardCore.AI.Chat.Claude.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Claude.Drivers;

/// <summary>
/// Display driver for the claude settings shape.
/// </summary>
public sealed class ClaudeSettingsDisplayDriver : SiteDisplayDriver<ClaudeSettings>
{
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<ClaudeSettingsDisplayDriver>("Authentication");

    private const string ProtectorPurpose = "CrestApps.OrchardCore.AI.Chat.Claude.Settings";
    private const string DefaultBaseUrl = "https://api.anthropic.com";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ClaudeClientService _claudeClientService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClaudeSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="claudeClientService">The claude client service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ClaudeSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IDataProtectionProvider dataProtectionProvider,
        ClaudeClientService claudeClientService,
        IStringLocalizer<ClaudeSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _dataProtectionProvider = dataProtectionProvider;
        _claudeClientService = claudeClientService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    public override IDisplayResult Edit(ISite site, ClaudeSettings settings, BuildEditorContext context)
    {
        return Initialize<ClaudeSettingsViewModel>("ClaudeSettings_Edit", async model =>
        {
            model.AuthenticationType = settings.AuthenticationType;
            model.BaseUrl = settings.BaseUrl;
            model.DefaultModel = settings.DefaultModel;
            model.HasApiKey = ProtectedSettingExtensions.HasSecret(settings.ProtectedApiKey);
            model.AuthenticationTypes =
            [
                new SelectListItem(S["Not configured"], nameof(ClaudeAuthenticationType.NotConfigured)),
                new SelectListItem(S["API key"], nameof(ClaudeAuthenticationType.ApiKey)),
            ];

            if (settings.AuthenticationType == ClaudeAuthenticationType.ApiKey &&
                model.HasApiKey)
            {
                var models = await _claudeClientService.ListModelsAsync();
                model.AvailableModels = ClaudeModelSelectListFactory.Build(models, settings.DefaultModel);
            }
            else
            {
                model.AvailableModels = ClaudeModelSelectListFactory.Build([], settings.DefaultModel);
            }
        })
        .Location(l => l.Zone("Content", "9").Card(_authenticationSource, "1"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ClaudePermissionProvider.ManageClaudeSettings));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, ClaudeSettings settings, UpdateEditorContext context)
    {
        // The page is shared with other AI settings. The fields weren't shown to someone who may not change them, so saving
        // the page would clear them.
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ClaudePermissionProvider.ManageClaudeSettings))
        {
            return null;
        }

        var model = new ClaudeSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var currentBaseUrl = string.IsNullOrWhiteSpace(settings.BaseUrl) ? DefaultBaseUrl : settings.BaseUrl;

        settings.AuthenticationType = model.AuthenticationType;
        settings.BaseUrl = string.IsNullOrWhiteSpace(model.BaseUrl) ? DefaultBaseUrl : model.BaseUrl.Trim();
        settings.DefaultModel = model.DefaultModel?.Trim();

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving to another server
        // must not hand the key to that server.
        var moved = !CredentialDestination.IsSameServer(currentBaseUrl, settings.BaseUrl);

        if (settings.AuthenticationType == ClaudeAuthenticationType.ApiKey)
        {
            settings.ProtectedApiKey = CredentialEditor.ApplySecret(
                context,
                _dataProtectionProvider,
                ProtectorPurpose,
                settings.ProtectedApiKey,
                model.ApiKey,
                moved,
                Prefix,
                nameof(model.ApiKey),
                S,
                S["API key is required."]);
        }
        else if (moved)
        {
            // No key is used now, but turning the API key back on later must not send the old one to the new server.
            settings.ProtectedApiKey = null;
        }

        return await EditAsync(site, settings, context);
    }
}
