using CrestApps.Core.AI.Copilot.Models;
using CrestApps.OrchardCore.AI.Chat.Copilot.Services;
using CrestApps.OrchardCore.AI.Chat.Copilot.Settings;
using CrestApps.OrchardCore.AI.Chat.Copilot.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Copilot.Drivers;

/// <summary>
/// Display driver for the copilot settings shape.
/// </summary>
public sealed class CopilotSettingsDisplayDriver : SiteDisplayDriver<CopilotSettings>
{
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<CopilotSettingsDisplayDriver>("Authentication");

    private const string ProtectorPurpose = "CrestApps.OrchardCore.AI.Chat.Copilot.Settings";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IAIEndpointPolicy _endpointPolicy;
    private readonly CopilotCallbackUrlProvider _callbackUrlProvider;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CopilotSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="endpointPolicy">The policy that keeps the base URL off the site's own network.</param>
    /// <param name="callbackUrlProvider">The callback url provider.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CopilotSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IAIEndpointPolicy endpointPolicy,
        CopilotCallbackUrlProvider callbackUrlProvider,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IHtmlLocalizer<CopilotSettingsDisplayDriver> htmlLocalizer,
        IStringLocalizer<CopilotSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _endpointPolicy = endpointPolicy;
        _callbackUrlProvider = callbackUrlProvider;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    public override IDisplayResult Edit(ISite site, CopilotSettings settings, BuildEditorContext context)
    {
        return Initialize<CopilotSettingsViewModel>("CopilotSettings_Edit", async model =>
        {
            var secretSettings = site.GetOrCreate<CopilotSecretSettings>();
            var clientSecret = new StoredSecret(settings.ProtectedClientSecret, secretSettings.ClientSecretSecretName);
            var apiKey = new StoredSecret(settings.ProtectedApiKey, secretSettings.ApiKeySecretName);

            model.AuthenticationType = settings.AuthenticationType;
            model.ClientId = settings.ClientId;
            model.ClientSecret = clientSecret.ToInput();
            model.HasSecret = clientSecret.IsSet;
            model.ComputedCallbackUrl = await _callbackUrlProvider.GetCallbackUrlAsync();

            // BYOK fields
            model.ProviderType = settings.ProviderType;
            model.BaseUrl = settings.BaseUrl;
            model.ApiKey = apiKey.ToInput();
            model.HasApiKey = apiKey.IsSet;
            model.WireApi = settings.WireApi ?? "completions";
            model.DefaultModel = settings.DefaultModel;
            model.AzureApiVersion = settings.AzureApiVersion;

            // Select list options
            model.AuthenticationTypes =
            [
                new SelectListItem(S["Not configured"], nameof(CopilotAuthenticationType.NotConfigured)),
                new SelectListItem(S["GitHub signed-in user"], nameof(CopilotAuthenticationType.GitHubOAuth)),
                new SelectListItem(S["API key (BYOK)"], nameof(CopilotAuthenticationType.ApiKey)),
            ];

            model.ProviderTypes =
            [
                new SelectListItem(S["OpenAI / OpenAI-compatible (Ollama, vLLM, etc.)"], "openai"),
                new SelectListItem(S["Azure OpenAI"], "azure"),
                new SelectListItem(S["Anthropic"], "anthropic"),
            ];

            model.WireApiOptions =
            [
                new SelectListItem(S["Chat completions (default)"], "completions"),
                new SelectListItem(S["Responses (GPT-5 series)"], "responses"),
            ];
        })
        .Location(l => l.Zone("Content", "8").Card(_authenticationSource, "1"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, CopilotPermissionProvider.ManageCopilotSettings));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, CopilotSettings settings, UpdateEditorContext context)
    {
        // The page is shared with other AI settings. The fields weren't shown to someone who may not change them, so saving
        // the page would clear them.
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, CopilotPermissionProvider.ManageCopilotSettings))
        {
            return null;
        }

        var model = new CopilotSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.AuthenticationType = model.AuthenticationType;

        var secretSettings = site.GetOrCreate<CopilotSecretSettings>();

        if (settings.AuthenticationType == CopilotAuthenticationType.GitHubOAuth)
        {
            // GitHub OAuth validation
            settings.ClientId = model.ClientId;

            if (string.IsNullOrWhiteSpace(settings.ClientId))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ClientId), S["Client ID is required."]);
            }

            var clientSecret = await _serviceProvider.ApplySecretAsync(ProtectorPurpose, new StoredSecret(settings.ProtectedClientSecret, secretSettings.ClientSecretSecretName), model.ClientSecret, context.Updater.ModelState, $"{Prefix}.{nameof(model.ClientSecret)}");

            settings.ProtectedClientSecret = clientSecret.ProtectedValue;
            secretSettings.ClientSecretSecretName = clientSecret.SecretName;
            site.Put(secretSettings);

            if (!clientSecret.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ClientSecret), S["Client secret is required."]);
            }
        }
        else if (settings.AuthenticationType == CopilotAuthenticationType.ApiKey)
        {
            // BYOK (API Key) validation
            var currentBaseUrl = settings.BaseUrl;

            settings.ProviderType = model.ProviderType;
            settings.BaseUrl = model.BaseUrl;
            settings.WireApi = model.WireApi;
            settings.DefaultModel = model.DefaultModel;
            settings.AzureApiVersion = model.AzureApiVersion;

            if (string.IsNullOrWhiteSpace(settings.ProviderType))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProviderType), S["Provider type is required."]);
            }

            if (string.IsNullOrWhiteSpace(settings.BaseUrl))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["Base URL is required."]);
            }
            else if (!_endpointPolicy.IsAllowed(settings.BaseUrl))
            {
                // The Copilot SDK builds its own transport, which the connect-time egress guard does not cover, so the base
                // URL is checked here, as every other AI endpoint is when it is saved.
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
            }

            if (string.IsNullOrWhiteSpace(settings.DefaultModel))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.DefaultModel), S["Default model is required."]);
            }

            var isAzure = string.Equals(settings.ProviderType, "azure", StringComparison.OrdinalIgnoreCase);

            // The editor never shows the stored key, so whoever changes the address may not know it. Moving to another
            // server must not hand the key to that server.
            var moved = !string.IsNullOrWhiteSpace(settings.BaseUrl) && CredentialDestination.IsAnotherServer(currentBaseUrl, settings.BaseUrl);

            var apiKey = await CredentialEditor.ApplySecretAsync(
                context,
                _serviceProvider,
                ProtectorPurpose,
                new StoredSecret(settings.ProtectedApiKey, secretSettings.ApiKeySecretName),
                model.ApiKey,
                moved,
                Prefix,
                nameof(model.ApiKey),
                S,
                isAzure ? S["API key is required for Azure provider."] : null,
                model.RemoveApiKey);

            settings.ProtectedApiKey = apiKey.ProtectedValue;
            secretSettings.ApiKeySecretName = apiKey.SecretName;
            site.Put(secretSettings);

            if (isAzure && string.IsNullOrWhiteSpace(settings.AzureApiVersion))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.AzureApiVersion), S["Azure API version is required for Azure provider."]);
            }
        }

        if (context.Updater.ModelState.IsValid)
        {
            // The next read of CopilotOptions sees these settings; the tenant keeps running.
            _optionsUpdateNotifier.RequestUpdate<CopilotOptions>();
        }

        return await EditAsync(site, settings, context);
    }
}
