using CrestApps.Core.AI;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Display driver that renders the MCP server settings on the site settings page, including the
/// authentication configuration and the opt-in selection of tools and tool instances exposed to MCP clients.
/// </summary>
public sealed class McpServerSettingsDisplayDriver : SiteDisplayDriver<McpServerSettings>
{
    private const string StoredKeyMarker = "stored";

    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<McpServerSettingsDisplayDriver>("Authentication");
    private static readonly LocalizationSource _exposedToolsSource = LocalizationSource.Create<McpServerSettingsDisplayDriver>("Exposed tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolInstanceAccessor _instanceAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;
    private readonly AIServiceIdentityWorkSnapshots _snapshots;
    private readonly AIOptions _aiOptions;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The registered AI tool definitions.</param>
    /// <param name="instanceAccessor">The accessor that resolves the tool instances the current user may assign.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="toolAccessEvaluator">The evaluator used to check tool access permissions.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="optionsUpdateNotifier">The options update notifier.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="snapshots">The snapshots of the work a service identity runs.</param>
    /// <param name="aiOptions">The AI options, which hold what each tool instance source requires.</param>
    public McpServerSettingsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolInstanceAccessor instanceAccessor,
        IAuthorizationService authorizationService,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IServiceProvider serviceProvider,
        IStringLocalizer<McpServerSettingsDisplayDriver> stringLocalizer,
        AIServiceIdentityWorkSnapshots snapshots = null,
        IOptions<AIOptions> aiOptions = null)
    {
        _snapshots = snapshots;
        _aiOptions = aiOptions?.Value ?? new AIOptions();
        _toolDefinitions = toolDefinitions.Value;
        _instanceAccessor = instanceAccessor;
        _authorizationService = authorizationService;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ISite site, McpServerSettings settings, BuildEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        var accessibleTools = await GetAccessibleToolsAsync();
        var accessibleInstances = await GetAccessibleInstancesAsync();
        var canExposeAllTools = await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.AccessAnyAITool);

        var toolsNeedingApproval = await GetSavedNeedingApprovalAsync(settings);

        // The tools and instances someone with more access chose are shown, and the user can't change them.
        var keptTools = AIToolPicker.GetKeptEntries(
            settings.Tools,
            accessibleTools.Keys.Concat(accessibleInstances.Select(instance => instance.Name)).Concat(toolsNeedingApproval.Select(tool => tool.ItemId)),
            _toolDefinitions.GetSelectableToolNames().Concat(await _instanceAccessor.GetInstanceNamesAsync()),
            _toolDefinitions);

        var results = new List<IDisplayResult>
        {
            Initialize<McpServerSettingsViewModel>("McpServerSettings_Edit", model =>
            {
                model.AuthenticationType = settings.AuthenticationType;
                model.RequireAccessPermission = settings.RequireAccessPermission;
                model.ExposeAllTools = settings.ExposeAllTools;
                model.ApiKey = GetStoredApiKey(settings).ToInput();
                model.HasApiKey = McpServerApiKeys.HasKey(settings);
                model.AuthenticationTypes =
                [
                    new SelectListItem(S["OpenID Connect"], nameof(McpServerAuthenticationType.OpenId)),
                    new SelectListItem(S["API key"], nameof(McpServerAuthenticationType.ApiKey)),
                    new SelectListItem(S["None (Anonymous access)"], nameof(McpServerAuthenticationType.None)),
                ];
            }).Location(l => l.Zone("Content", "10").Card(_authenticationSource, "10"))
            .OnGroup(SettingsGroupId),
            Initialize<McpServerSettingsViewModel>("McpServerSettingsTools_Edit", model =>
            {
                model.ExposeAllTools = settings.ExposeAllTools;
                model.CanExposeAllTools = canExposeAllTools;
            }).Location(l => l.Zone("Content", "10.1").Card(_exposedToolsSource, "20"))
            .OnGroup(SettingsGroupId),
        };

        if (accessibleTools.Count > 0 || keptTools.Length > 0 || toolsNeedingApproval.Length > 0)
        {
            results.Add(Initialize<EditProfileToolsViewModel>("EditProfileTools_Edit", model =>
            {
                // A tool saved under an old alias or in other casing is ticked under its current name.
                var selected = AIToolPicker.GetTicked(settings.Tools, _toolDefinitions);

                model.KeptTools = keptTools;
                model.ToolsNeedingApproval = toolsNeedingApproval;
                model.Tools = accessibleTools
                    .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"])
                    .OrderBy(group => group.Key)
                    .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
                    {
                        ItemId = entry.Key,
                        DisplayText = entry.Value.Title,
                        Description = entry.Value.Description,
                        IsSelected = selected.Contains(entry.Key),
                    }).OrderBy(entry => entry.DisplayText).ToArray());
            }).Location(l => l.Zone("Content", "10.5").Card(_exposedToolsSource, "20"))
            .OnGroup(SettingsGroupId));
        }

        if (accessibleInstances.Count > 0)
        {
            results.Add(Initialize<EditToolInstancesViewModel>("EditToolInstances_Edit", model =>
            {
                var selected = settings.Tools ?? [];

                model.Instances = accessibleInstances
                    .Select(instance => new ToolInstanceEntry
                    {
                        Name = instance.Name,
                        Description = instance.Description,
                        IsSelected = selected.Contains(instance.Name, StringComparer.OrdinalIgnoreCase),
                    })
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }).Location(l => l.Zone("Content", "10.6").Card(_exposedToolsSource, "20"))
            .OnGroup(SettingsGroupId));
        }

        return Combine([.. results]);
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, McpServerSettings settings, UpdateEditorContext context)
    {
        var accessBefore = GetAccessSettings(settings);

        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, McpServerPermissionsProvider.ManageMcpServerSettings))
        {
            return null;
        }

        // The key editor, which runs after this one, refuses a new key or authentication for a role the user may not
        // choose: the stronger role would answer to a key the user set. Each driver gets its own copy of the settings, so
        // what they were is remembered for the site.
        _snapshots?.Remember(site, McpServerKeyIdentityDisplayDriver.GetKeyWork(settings), McpServerKeyIdentityDisplayDriver.KeyWorkKind);
        _snapshots?.Remember(site, settings.AuthenticationType.ToString(), McpServerHostSettingsDisplayDriver.AuthenticationKind);

        var model = new McpServerSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var toolsModel = new EditProfileToolsViewModel();
        var instancesModel = new EditToolInstancesViewModel();

        await context.Updater.TryUpdateModelAsync(toolsModel, Prefix);
        await context.Updater.TryUpdateModelAsync(instancesModel, Prefix);

        var storedApiKey = GetStoredApiKey(settings);
        var apiKey = storedApiKey;
        string newApiKey = null;

        // The key is only on screen, and only checked, for the authentication type that uses it.
        if (model.AuthenticationType == McpServerAuthenticationType.ApiKey)
        {
            newApiKey = model.ApiKey?.Value?.Trim();
            apiKey = await _serviceProvider.ApplySecretAsync(McpServerSettings.ProtectionPurpose, storedApiKey, model.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(model.ApiKey)}");

            if (!apiKey.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["The API key is required when the API key authentication type is selected."]);
            }
            else if (apiKey != storedApiKey)
            {
                // A key kept in a secret has to be as strong as one entered here.
                var enteredKey = string.IsNullOrWhiteSpace(apiKey.SecretName)
                    ? newApiKey
                    : await _serviceProvider.ReadSecretAsync(McpServerSettings.ProtectionPurpose, apiKey, _serviceProvider.GetService<ILogger<McpServerSettingsDisplayDriver>>());

                if (string.IsNullOrWhiteSpace(enteredKey) || McpServerApiKeys.IsTooShort(enteredKey))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["The API key must have at least {0} characters. Use Generate to create a strong one.", McpServerApiKeys.MinimumLength]);
                }
            }
        }

        if (!context.Updater.ModelState.IsValid)
        {
            return await EditAsync(site, settings, context);
        }

        var accessibleTools = await GetAccessibleToolsAsync();
        var accessibleInstances = await GetAccessibleInstancesAsync();

        var selectedToolKeys = toolsModel.GetSelectedToolNames();

        var selectedInstanceNames = instancesModel.Instances?
            .Where(entry => entry.IsSelected)
            .Select(entry => entry.Name) ?? [];

        // A user changes only the tools and instances they may pick: a tampered post adds nothing, and the ones someone
        // with more access chose stay, also when the user sees none.
        var tools = AIToolPicker.Merge(
            selectedToolKeys.Concat(selectedInstanceNames),
            settings.Tools,
            accessibleTools.Keys
                .Concat(accessibleInstances.Select(instance => instance.Name))
                .Concat((await GetSavedNeedingApprovalAsync(settings)).Select(tool => tool.ItemId)),
            _toolDefinitions.GetSelectableToolNames().Concat(await _instanceAccessor.GetInstanceNamesAsync()),
            _toolDefinitions);

        if (apiKey == storedApiKey)
        {
            // A key an older version kept in plain text, or encrypted, is replaced with its hash.
            McpServerApiKeys.Protect(settings, _serviceProvider.GetRequiredService<IDataProtectionProvider>(), _serviceProvider.GetService<ILogger<McpServerSettingsDisplayDriver>>());
        }
        else if (!string.IsNullOrWhiteSpace(apiKey.SecretName))
        {
            McpServerApiKeys.SetSecretName(settings, apiKey.SecretName);
        }
        else
        {
            // The site keeps only the hash of the key.
            McpServerApiKeys.SetKey(settings, newApiKey);
        }

        settings.AuthenticationType = model.AuthenticationType;
        settings.RequireAccessPermission = model.RequireAccessPermission;
        settings.Tools = [.. tools];

        // Exposing every tool hands MCP clients tools the user may not pick, so only a user who may pick every tool can
        // change it; for anyone else the saved value stays.
        if (await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.AccessAnyAITool))
        {
            settings.ExposeAllTools = model.ExposeAllTools;
        }

        _optionsUpdateNotifier.RequestUpdate<McpServerOptions>();

        await AIToolAccessSettingsChanges.RecordAsync(_httpContextAccessor, AIToolAccessSettingsChanges.SettingsResourceType, "McpServer", "MCP server", accessBefore, GetAccessSettings(settings), context.Updater.ModelState);

        return await EditAsync(site, settings, context);
    }

    // The box for the key only has to know that a key is stored: its hash is not the key, so it doesn't leave the settings.
    private static StoredSecret GetStoredApiKey(McpServerSettings settings)
        => new(McpServerApiKeys.GetHash(settings) is null ? null : StoredKeyMarker, settings.ApiKeySecretName);

    // What decides who may use the server's tools, for the record of access changes.
    internal static IReadOnlyDictionary<string, AIToolAccessSnapshot> GetAccessSettings(McpServerSettings settings)
        => AIToolAccessSettingsChanges.Build(
            ("authentication", AIToolAccessSnapshots.ForValue(settings.AuthenticationType.ToString(), (_, after) => after == AIToolAccessChangeRecorder.ToJson(nameof(McpServerAuthenticationType.None)))),
            ("require access permission", AIToolAccessSettingsChanges.ForSwitch(settings.RequireAccessPermission) is { } required ? required with { Loosens = (_, after) => after == AIToolAccessChangeRecorder.ToJson("false") } : null),
            ("expose all tools", AIToolAccessSettingsChanges.ForSwitch(settings.ExposeAllTools)),
            ("tools", AIToolAccessSettingsChanges.ForList(settings.Tools)));

    // A saved tool or instance that needs an approval isn't offered to MCP clients; a user who may pick it can remove it.
    private async Task<ToolEntry[]> GetSavedNeedingApprovalAsync(McpServerSettings settings)
        => await _toolAccessEvaluator.GetSavedNeedingApprovalAsync(_httpContextAccessor.HttpContext.User, settings.Tools, _toolDefinitions, (await _instanceAccessor.GetAccessibleInstancesAsync())
            .Where(instance => _aiOptions.GetEffectiveAccess(instance).RequiresApproval)
            .Select(instance => instance.Name));

    private async Task<List<AIToolInstance>> GetAccessibleInstancesAsync()
    {
        // An instance that needs an approval is never exposed, so it isn't listed either.
        return [.. (await _instanceAccessor.GetAccessibleInstancesAsync())
            .Where(instance => !_aiOptions.GetEffectiveAccess(instance).RequiresApproval)];
    }

    private async Task<Dictionary<string, AIToolDefinitionEntry>> GetAccessibleToolsAsync()
    {
        var accessibleTools = new Dictionary<string, AIToolDefinitionEntry>();

        if (_toolDefinitions.Tools.Count == 0)
        {
            return accessibleTools;
        }

        var user = _httpContextAccessor.HttpContext.User;

        // A tool that needs an approval is never exposed, because nobody can approve an MCP client's call, so it isn't listed.
        foreach (var tool in _toolDefinitions.GetSelectableTools().Where(tool => !tool.Value.RequiresApproval))
        {
            if (await _toolAccessEvaluator.IsAuthorizedAsync(user, tool.Key))
            {
                accessibleTools[tool.Key] = tool.Value;
            }
        }

        return accessibleTools;
    }
}
