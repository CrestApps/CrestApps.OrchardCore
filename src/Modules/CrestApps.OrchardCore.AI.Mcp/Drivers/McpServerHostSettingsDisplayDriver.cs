using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Edits the hosts and browser origins the MCP server answers, the audience of its OpenID tokens, and the prompts and
/// resources it exposes. Prompts and resources are exposed only when picked; exposing all of them needs the Access any
/// AI tool permission, like exposing all tools.
/// </summary>
public sealed class McpServerHostSettingsDisplayDriver : SiteDisplayDriver<McpServerSettings>
{
    private static readonly LocalizationSource _hostsSource = LocalizationSource.Create<McpServerHostSettingsDisplayDriver>("Hosts and origins");
    private static readonly LocalizationSource _promptsAndResourcesSource = LocalizationSource.Create<McpServerHostSettingsDisplayDriver>("Exposed prompts and resources");

    private readonly IServiceProvider _serviceProvider;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    internal readonly IStringLocalizer S;

    /// <inheritdoc/>
    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerHostSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, which give the prompt and resource catalogs when their features are on.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="optionsUpdateNotifier">Refreshes the MCP server options after a save.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpServerHostSettingsDisplayDriver(
        IServiceProvider serviceProvider,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<McpServerHostSettingsDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ISite site, McpServerSettings settings, BuildEditorContext context)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (!await _authorizationService.AuthorizeAsync(httpContext?.User, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        var canExposeAll = await _authorizationService.AuthorizeAsync(httpContext.User, AIPermissions.AccessAnyAITool);
        var prompts = await GetPromptsAsync();
        var resources = await GetResourcesAsync();

        return Combine(
            Initialize<McpServerHostSettingsViewModel>("McpServerHostSettings_Edit", model =>
            {
                model.AllowedHosts = string.Join(Environment.NewLine, settings.AllowedHosts ?? []);
                model.AllowedOrigins = string.Join(Environment.NewLine, settings.AllowedOrigins ?? []);
                model.OpenIdAudience = settings.OpenIdAudience;
                model.OpenIdAuthorizationServer = settings.OpenIdAuthorizationServer;
                model.DefaultAudience = McpProtectedResource.GetResourceUrl(httpContext.Request);
                model.MetadataUrl = McpProtectedResource.GetMetadataUrl(httpContext.Request);
            }).Location(l => l.Zone("Content", "10.08").Card(_hostsSource, "15"))
            .OnGroup(SettingsGroupId),
            Initialize<McpServerCapabilitiesViewModel>("McpServerCapabilities_Edit", model =>
            {
                model.CanExposeAll = canExposeAll;
                model.ExposeAllPrompts = settings.ExposeAllPrompts;
                model.ExposeAllResources = settings.ExposeAllResources;
                model.Prompts = [.. prompts.Select(entry => Tick(entry, settings.Prompts))];
                model.Resources = [.. resources.Select(entry => Tick(entry, settings.Resources))];
            }).Location(l => l.Zone("Content", "10.9").Card(_promptsAndResourcesSource, "30"))
            .OnGroup(SettingsGroupId));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, McpServerSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        var hostsModel = new McpServerHostSettingsViewModel();
        var capabilitiesModel = new McpServerCapabilitiesViewModel();

        await context.Updater.TryUpdateModelAsync(hostsModel, Prefix);
        await context.Updater.TryUpdateModelAsync(capabilitiesModel, Prefix);

        settings.AllowedHosts = SplitLines(hostsModel.AllowedHosts);
        settings.AllowedOrigins = [.. SplitLines(hostsModel.AllowedOrigins).Select(origin => origin.TrimEnd('/'))];

        foreach (var origin in settings.AllowedOrigins)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.PathAndQuery != "/")
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(hostsModel.AllowedOrigins), S["'{0}' is not an origin. Enter a scheme and a host, such as https://app.example.com.", origin]);
            }
        }

        settings.OpenIdAudience = string.IsNullOrWhiteSpace(hostsModel.OpenIdAudience) ? null : hostsModel.OpenIdAudience.Trim();
        settings.OpenIdAuthorizationServer = string.IsNullOrWhiteSpace(hostsModel.OpenIdAuthorizationServer) ? null : hostsModel.OpenIdAuthorizationServer.Trim();

        // Only prompts and resources that exist are kept.
        var promptNames = (await GetPromptsAsync()).Select(entry => entry.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resourceIds = (await GetResourcesAsync()).Select(entry => entry.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        settings.Prompts = [.. (capabilitiesModel.SelectedPrompts ?? []).Where(promptNames.Contains).Distinct(StringComparer.OrdinalIgnoreCase)];
        settings.Resources = [.. (capabilitiesModel.SelectedResources ?? []).Where(resourceIds.Contains).Distinct(StringComparer.OrdinalIgnoreCase)];

        // Exposing every prompt or resource, including the ones added later, is not limited to what the user picked,
        // so only a user who may pick every AI tool can change it; for anyone else the saved value stays.
        if (await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAnyAITool))
        {
            settings.ExposeAllPrompts = capabilitiesModel.ExposeAllPrompts;
            settings.ExposeAllResources = capabilitiesModel.ExposeAllResources;
        }

        _optionsUpdateNotifier.RequestUpdate<McpServerOptions>();

        return await EditAsync(site, settings, context);
    }

    private async Task<IReadOnlyList<McpServerCapabilityEntry>> GetPromptsAsync()
    {
        var catalog = _serviceProvider.GetService<ICatalog<McpPrompt>>();

        if (catalog is null)
        {
            return [];
        }

        return [.. (await catalog.GetAllAsync())
            .Where(prompt => !string.IsNullOrEmpty(prompt.Name))
            .Select(prompt => new McpServerCapabilityEntry
            {
                Value = prompt.Name,
                Title = prompt.Name,
                Description = prompt.Prompt?.Description,
            })
            .OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<IReadOnlyList<McpServerCapabilityEntry>> GetResourcesAsync()
    {
        var catalog = _serviceProvider.GetService<ICatalog<McpResource>>();

        if (catalog is null)
        {
            return [];
        }

        return [.. (await catalog.GetAllAsync())
            .Where(resource => !string.IsNullOrEmpty(resource.ItemId))
            .Select(resource => new McpServerCapabilityEntry
            {
                Value = resource.ItemId,
                Title = string.IsNullOrWhiteSpace(resource.DisplayText) ? resource.Resource?.Name ?? resource.ItemId : resource.DisplayText,
                Description = resource.Resource?.Uri,
            })
            .OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)];
    }

    private static McpServerCapabilityEntry Tick(McpServerCapabilityEntry entry, IList<string> selected)
        => new()
        {
            Value = entry.Value,
            Title = entry.Title,
            Description = entry.Description,
            IsSelected = selected?.Contains(entry.Value, StringComparer.OrdinalIgnoreCase) == true,
        };

    private static List<string> SplitLines(string value)
        => [.. (value ?? string.Empty)
            .Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
}
