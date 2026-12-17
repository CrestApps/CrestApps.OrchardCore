using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Display driver that presents the tool selection UI on AI profiles,
/// allowing administrators to choose which AI tools are available for a profile.
/// </summary>
internal sealed class AIProfileToolsDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileToolsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<AIProfileToolsDisplayDriver>("Agents and tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The options containing registered AI tool definitions.</param>
    /// <param name="toolAccessEvaluator">The evaluator for checking tool access permissions.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor for retrieving the current user.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AIProfileToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfile profile, BuildEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        // Filter tools based on user permissions
        var user = _httpContextAccessor.HttpContext.User;
        var accessibleTools = new Dictionary<string, AIToolDefinitionEntry>();

        foreach (var tool in _toolDefinitions.GetSelectableTools())
        {
            // Check if user has access to this tool
            if (await _toolAccessEvaluator.IsAuthorizedAsync(user, tool.Key))
            {
                accessibleTools[tool.Key] = tool.Value;
            }
        }

        if (accessibleTools.Count == 0)
        {
            return null;
        }

        return Initialize<EditProfileToolsViewModel>("EditProfileTools_Edit", model =>
        {
            var selectedNames = GetSelectedToolNames(profile);

            model.Tools = accessibleTools
            .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"])
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
            {
                ItemId = entry.Key,
                DisplayText = entry.Value.Title,
                Description = entry.Value.Description,
                IsSelected = selectedNames?.Contains(entry.Key) ?? false,
            }).OrderBy(entry => entry.DisplayText).ToArray());
        }).Location(l => l.Zone("Content", "7").Tab(_capabilitiesSource, "8").Card(_agentsAndToolsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var model = new EditProfileToolsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var selectedToolKeys = model.GetSelectedToolNames();

        var metadata = new FunctionInvocationMetadata();

        if (selectedToolKeys is null || !selectedToolKeys.Any())
        {
            metadata.Names = [];
        }
        else
        {
            metadata.Names = _toolDefinitions.GetSelectableTools().Keys
                .Intersect(selectedToolKeys)
                .ToArray();
        }

        profile.Put(metadata);

        // Remove the legacy property key if it exists to complete migration.
        profile.Properties.Remove("AIProfileFunctionInvocationMetadata");

        return Edit(profile, context);
    }

    /// <summary>
    /// Reads tool names from the current key, falling back to the legacy key for backward compatibility.
    /// </summary>
    private static string[] GetSelectedToolNames(AIProfile profile)
    {
        var metadata = profile.GetOrCreate<FunctionInvocationMetadata>();

        if (metadata.Names is { Length: > 0 })
        {
            return metadata.Names;
        }

        // Fall back to the legacy property key used in earlier versions.
        var legacyMetadata = profile.Get<FunctionInvocationMetadata>("AIProfileFunctionInvocationMetadata");

        if (legacyMetadata?.Names is { Length: > 0 })
        {
            return legacyMetadata.Names;
        }

        return null;
    }
}
