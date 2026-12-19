using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.AspNetCore.Authorization;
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
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The options containing registered AI tool definitions.</param>
    /// <param name="toolAccessEvaluator">The evaluator for checking tool access permissions.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor for retrieving the current user.</param>
    /// <param name="authorizationService">The authorization service, to tell who may remove unavailable tools.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AIProfileToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AIProfileToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfile profile, BuildEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        // The editor lists the tools the user may pick, and shows the ones someone with more access chose without letting
        // the user change them.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);
        var selectedNames = GetSelectedToolNames(profile);
        var ticked = AIToolPickerSelection.GetTicked(selectedNames, _toolDefinitions);
        var keptTools = AIToolPickerSelection.GetKeptEntries(selectedNames, accessibleTools.Keys, _toolDefinitions.GetSelectableToolNames(), _toolDefinitions);
        var unavailableTools = AIToolPickerSelection.GetUnavailableTools(selectedNames, _toolDefinitions);

        if (accessibleTools.Count == 0 && keptTools.Length == 0 && unavailableTools.Length == 0)
        {
            return null;
        }

        var canRemoveUnavailable = unavailableTools.Length > 0 && await _authorizationService.MayRemoveUnavailableToolsAsync(user);

        return Initialize<EditProfileToolsViewModel>("EditProfileTools_Edit", model =>
        {
            model.KeptTools = keptTools;
            model.UnavailableToolNames = unavailableTools;
            model.CanRemoveUnavailableTools = canRemoveUnavailable;
            model.Tools = accessibleTools
            .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"])
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
            {
                ItemId = entry.Key,
                DisplayText = entry.Value.Title,
                Description = entry.Value.Description,
                IsSelected = ticked.Contains(entry.Key),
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

        // A user changes only the tools they may pick: a tampered post adds nothing, and the tools someone with more
        // access chose stay, also when the user sees none.
        // A tool that can't be picked at all, such as the tool of a feature that is off, stays unless the user may pick
        // every tool and unticked it.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);

        var metadata = new FunctionInvocationMetadata
        {
            Names = AIToolPickerSelection.MergeTools(
                model.GetSelectedToolNames(),
                GetSelectedToolNames(profile),
                accessibleTools.Keys,
                _toolDefinitions,
                await _authorizationService.MayRemoveUnavailableToolsAsync(user)),
        };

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
