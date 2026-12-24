using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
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
    /// <summary>
    /// The kind the authentication type is remembered under while the page is saved.
    /// </summary>
    internal const string AuthenticationKind = "McpServerAuthentication";

    private static readonly LocalizationSource _hostsSource = LocalizationSource.Create<McpServerHostSettingsDisplayDriver>("Hosts and origins");
    private static readonly LocalizationSource _promptsAndResourcesSource = LocalizationSource.Create<McpServerHostSettingsDisplayDriver>("Exposed prompts and resources");

    private readonly IServiceProvider _serviceProvider;
    private readonly AIServiceIdentityWorkSnapshots _snapshots;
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
    /// <param name="snapshots">What the settings were before the page was saved.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="optionsUpdateNotifier">Refreshes the MCP server options after a save.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpServerHostSettingsDisplayDriver(
        IServiceProvider serviceProvider,
        AIServiceIdentityWorkSnapshots snapshots,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<McpServerHostSettingsDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _snapshots = snapshots;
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
                model.OpenIdScopes = string.Join(Environment.NewLine, settings.OpenIdScopes ?? []);
                model.DefaultAudience = McpProtectedResource.GetResourceUrl(site.BaseUrl, settings, httpContext.Request);
                model.MetadataUrl = McpProtectedResource.GetMetadataUrl(site.BaseUrl, settings, httpContext.Request);
                model.RefusesEveryToken = RefusesEveryToken(site, settings);
            }).Location(l => l.Zone("Content", "10.08").Card(_hostsSource, "15"))
            .OnGroup(SettingsGroupId),
            Initialize<McpServerCapabilitiesViewModel>("McpServerCapabilities_Edit", model =>
            {
                model.CanExposeAll = canExposeAll;
                model.ExposeAllPrompts = settings.ExposeAllPrompts;
                model.ExposeAllResources = settings.ExposeAllResources;
                model.Prompts = [.. prompts.Select(entry => Tick(entry, settings.Prompts)), .. Unavailable(settings.Prompts, prompts)];
                model.Resources = [.. resources.Select(entry => Tick(entry, settings.Resources)), .. Unavailable(settings.Resources, resources)];
            }).Location(l => l.Zone("Content", "10.9").Card(_promptsAndResourcesSource, "30"))
            .OnGroup(SettingsGroupId));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, McpServerSettings settings, UpdateEditorContext context)
    {
        var accessBefore = GetAccessSettings(settings);

        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        var hostsModel = new McpServerHostSettingsViewModel();
        var capabilitiesModel = new McpServerCapabilitiesViewModel();

        await context.Updater.TryUpdateModelAsync(hostsModel, Prefix);
        await context.Updater.TryUpdateModelAsync(capabilitiesModel, Prefix);

        var allowedHostsBefore = settings.AllowedHosts ?? [];
        var audienceBefore = settings.OpenIdAudience;

        settings.AllowedHosts = SplitLines(hostsModel.AllowedHosts);

        // The page is shared with other AI settings, so a host saved before this check doesn't keep them from being saved.
        foreach (var host in settings.AllowedHosts.Except(allowedHostsBefore, StringComparer.OrdinalIgnoreCase))
        {
            if (!McpProtectedResource.IsHostPattern(host))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(hostsModel.AllowedHosts), S["'{0}' is not a host name. Enter only the name, without a scheme, a port or a path, such as example.com or *.example.com.", host]);
            }
        }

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
        settings.OpenIdScopes = SplitLines(hostsModel.OpenIdScopes);

        // With OpenID, a token must be issued for this server. Its URL is known only from the site's base URL or, with
        // allowed hosts, from the request; without either, or an audience entered here, every token would be refused.
        // The page is shared with other AI settings, which a server left like that before must not keep from being saved:
        // the editor shows a warning then.
        var hasChanged = _snapshots.HasChanged(site, settings.AuthenticationType.ToString(), AuthenticationKind) ||
            !string.Equals(audienceBefore, settings.OpenIdAudience, StringComparison.Ordinal) ||
            !allowedHostsBefore.SequenceEqual(settings.AllowedHosts, StringComparer.OrdinalIgnoreCase);

        if (hasChanged && RefusesEveryToken(site, settings))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(hostsModel.OpenIdAudience), S["With OpenID Connect, set the site's base URL (Settings → General), list allowed hosts, or enter a token audience, so the MCP server knows which tokens were issued for it."]);
        }

        // Only prompts and resources that exist are kept.
        var promptNames = (await GetPromptsAsync()).Select(entry => entry.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resourceIds = (await GetResourcesAsync()).Select(entry => entry.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var mayPickAll = await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAnyAITool);

        settings.Prompts = KeepSelection(capabilitiesModel.SelectedPrompts, settings.Prompts, promptNames, mayPickAll);
        settings.Resources = KeepSelection(capabilitiesModel.SelectedResources, settings.Resources, resourceIds, mayPickAll);

        // Exposing every prompt or resource, including the ones added later, is not limited to what the user picked,
        // so only a user who may pick every AI tool can change it; for anyone else the saved value stays.
        if (mayPickAll)
        {
            settings.ExposeAllPrompts = capabilitiesModel.ExposeAllPrompts;
            settings.ExposeAllResources = capabilitiesModel.ExposeAllResources;
        }

        _optionsUpdateNotifier.RequestUpdate<McpServerOptions>();

        await AIToolAccessSettingsChanges.RecordAsync(_httpContextAccessor, AIToolAccessSettingsChanges.SettingsResourceType, "McpServerHost", "MCP server host", accessBefore, GetAccessSettings(settings), context.Updater.ModelState);

        return await EditAsync(site, settings, context);
    }

    private bool RefusesEveryToken(ISite site, McpServerSettings settings)
        => settings.AuthenticationType == McpServerAuthenticationType.OpenId &&
            McpProtectedResource.GetAcceptedAudiences(site.BaseUrl, settings, _httpContextAccessor.HttpContext?.Request).Count == 0;

    // What decides who may reach the server and use its prompts and resources, for the record of access changes.
    internal static IReadOnlyDictionary<string, AIToolAccessSnapshot> GetAccessSettings(McpServerSettings settings)
        => AIToolAccessSettingsChanges.Build(
            ("expose all prompts", AIToolAccessSettingsChanges.ForSwitch(settings.ExposeAllPrompts)),
            ("prompts", AIToolAccessSettingsChanges.ForList(settings.Prompts)),
            ("expose all resources", AIToolAccessSettingsChanges.ForSwitch(settings.ExposeAllResources)),
            ("resources", AIToolAccessSettingsChanges.ForList(settings.Resources)),
            // No allowed host means no Host check, so clearing the list lets more in, and a first host restricts.
            ("allowed hosts", AIToolAccessSnapshots.ForRestrictingEntries(settings.AllowedHosts?.Where(value => !string.IsNullOrEmpty(value)).Order(StringComparer.Ordinal).ToList())),
            ("allowed origins", AIToolAccessSettingsChanges.ForList(settings.AllowedOrigins)),
            ("OpenID audience", AIToolAccessSnapshots.ForValue(settings.OpenIdAudience)),
            ("OpenID scopes", AIToolAccessSettingsChanges.ForList(settings.OpenIdScopes)));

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

    /// <summary>
    /// Keeps the ticked names that are in the catalog, and the saved names that are not: those were set by code or a
    /// recipe and the editor shows them as unavailable. A user who may pick every AI tool may untick them, as on the tool
    /// pickers; for anyone else a save keeps them.
    /// </summary>
    /// <param name="posted">The ticked names.</param>
    /// <param name="saved">The saved names.</param>
    /// <param name="known">The names in the catalog.</param>
    /// <param name="mayRemoveUnknown">Whether the user may untick a saved name the catalog does not list.</param>
    /// <returns>The names to save.</returns>
    internal static List<string> KeepSelection(IEnumerable<string> posted, IEnumerable<string> saved, ISet<string> known, bool mayRemoveUnknown = false)
    {
        var postedNames = new HashSet<string>(posted ?? [], StringComparer.OrdinalIgnoreCase);
        var unknown = (saved ?? []).Where(name => !string.IsNullOrWhiteSpace(name) && !known.Contains(name));

        return [.. postedNames.Where(known.Contains)
            .Concat(mayRemoveUnknown ? unknown.Where(postedNames.Contains) : unknown)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static IEnumerable<McpServerCapabilityEntry> Unavailable(IEnumerable<string> saved, IEnumerable<McpServerCapabilityEntry> known)
    {
        var names = known.Select(entry => entry.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return (saved ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name) && !names.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new McpServerCapabilityEntry
            {
                Value = name,
                Title = name,
                IsSelected = true,
                IsUnavailable = true,
            });
    }

    private static List<string> SplitLines(string value)
        => [.. (value ?? string.Empty)
            .Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
}
