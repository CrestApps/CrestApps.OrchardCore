using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.AI.Workflows.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.AI.Workflows.Drivers;

/// <summary>
/// Display driver that contributes the tools selection to the
/// <see cref="AICompletionWithConfigTask"/> workflow activity Capabilities tab.
/// </summary>
public sealed class AICompletionWithConfigToolsDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AICompletionWithConfigToolsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _toolsSource = LocalizationSource.Create<AICompletionWithConfigToolsDisplayDriver>("Tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The AI tool definition options.</param>
    /// <param name="toolAccessEvaluator">The evaluator that tells which tools the editing user may pick.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the editing user.</param>
    /// <param name="authorizationService">The authorization service, to tell who may remove unavailable tools.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AICompletionWithConfigToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AICompletionWithConfigToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AICompletionWithConfigTask activity, BuildEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        // The editor lists only the tools the editing user may pick, as the profile editors do; the ones someone with
        // more access chose are shown as kept.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);
        var selectedNames = activity.Interaction.ToolNames ?? [];
        var ticked = AIToolPicker.GetTicked(selectedNames, _toolDefinitions);
        var keptTools = AIToolPicker.GetKeptEntries(selectedNames, accessibleTools.Keys, _toolDefinitions.GetSelectableToolNames(), _toolDefinitions);
        var unavailableTools = AIToolPicker.GetUnavailableTools(selectedNames, _toolDefinitions);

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
                .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"].Value)
                .OrderBy(group => group.Key)
                .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
                {
                    ItemId = entry.Key,
                    DisplayText = entry.Value.Title,
                    Description = entry.Value.Description,
                    IsSelected = ticked.Contains(entry.Key),
                }).OrderBy(entry => entry.DisplayText).ToArray());
        }).Location(l => l.Zone("Content", "1").Tab(_capabilitiesSource, "3").Card(_toolsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AICompletionWithConfigTask activity, UpdateEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var model = new EditProfileToolsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A user changes only the tools they may pick; the ones someone with more access chose stay.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);
        var interaction = activity.Interaction;

        interaction.ToolNames = [.. AIToolPicker.MergeTools(
            model.GetSelectedToolNames(),
            interaction.ToolNames,
            accessibleTools.Keys,
            _toolDefinitions,
            await _authorizationService.MayRemoveUnavailableToolsAsync(user))];

        activity.Interaction = interaction;

        return await EditAsync(activity, context);
    }
}
