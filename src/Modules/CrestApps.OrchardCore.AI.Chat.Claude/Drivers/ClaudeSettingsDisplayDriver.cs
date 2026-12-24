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
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClaudeSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="claudeClientService">The claude client service.</param>
    /// <param name="endpointPolicy">The policy that keeps the base URL off the site's own network.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ClaudeSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IDataProtectionProvider dataProtectionProvider,
        ClaudeClientService claudeClientService,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<ClaudeSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _dataProtectionProvider = dataProtectionProvider;
        _claudeClientService = claudeClientService;
        _endpointPolicy = endpointPolicy;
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
        // The editor is shown only to those who may manage the settings; the AI settings group can be posted by others.
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ClaudePermissionProvider.ManageClaudeSettings))
        {
            return null;
        }

        var model = new ClaudeSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var baseUrl = string.IsNullOrWhiteSpace(model.BaseUrl) ? DefaultBaseUrl : model.BaseUrl.Trim();

        // The Anthropic SDK builds its own transport, which the connect-time egress guard does not cover, so the base URL is
        // checked here, as every other AI endpoint is when it is saved.
        if (!_endpointPolicy.IsAllowed(baseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        // The stored key was given for the stored base URL, blank being Anthropic's own; another scheme, host or port drops
        // it in any mode, so a user who never saw it can't send it to a host of their own.
        settings.ProtectedApiKey = SecretDestination.Keep(
            settings.ProtectedApiKey,
            SecretDestination.SameOrigin(string.IsNullOrWhiteSpace(settings.BaseUrl) ? DefaultBaseUrl : settings.BaseUrl, baseUrl));
        settings.AuthenticationType = model.AuthenticationType;
        settings.BaseUrl = baseUrl;
        settings.DefaultModel = model.DefaultModel?.Trim();

        if (settings.AuthenticationType == ClaudeAuthenticationType.ApiKey)
        {
            settings.ProtectedApiKey = _dataProtectionProvider.ApplySecret(ProtectorPurpose, settings.ProtectedApiKey, model.ApiKey);

            if (!ProtectedSettingExtensions.HasSecret(settings.ProtectedApiKey))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["API key is required."]);
            }
        }

        return await EditAsync(site, settings, context);
    }
}
