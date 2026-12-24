using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.AI.Workflows.Models;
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
/// <see cref="AICompletionWithConfigTask"/> workflow activity Capabilities tab. As on an AI profile, the editor offers
/// only the tools the user may use, and the same rule applies on save (SEC-A3).
/// </summary>
public sealed class AICompletionWithConfigToolsDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AICompletionWithConfigToolsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _toolsSource = LocalizationSource.Create<AICompletionWithConfigToolsDisplayDriver>("Tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The AI tool definition options.</param>
    /// <param name="toolAccessEvaluator">The evaluator for checking tool access permissions.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor for retrieving the current user.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AICompletionWithConfigToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AICompletionWithConfigToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AICompletionWithConfigTask activity, BuildEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = new Dictionary<string, AIToolDefinitionEntry>();

        foreach (var tool in _toolDefinitions.GetSelectableTools())
        {
            if (user is not null && await _toolAccessEvaluator.IsAuthorizedAsync(user, tool.Key))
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
            var interaction = activity.Interaction;

            model.Tools = accessibleTools
                .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"].Value)
                .OrderBy(group => group.Key)
                .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
                {
                    ItemId = entry.Key,
                    DisplayText = entry.Value.Title,
                    Description = entry.Value.Description,
                    IsSelected = interaction.ToolNames?.Contains(entry.Key) ?? false,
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

        var selectedToolKeys = model.GetSelectedToolNames();

        var interaction = activity.Interaction;
        var user = _httpContextAccessor.HttpContext?.User;

        // The editor shows only the tools the user may use, but a request can post any key: the same rule applies on
        // save, and tools already on the activity that the user can't see are kept.
        interaction.ToolNames = [.. await AIToolSelectionFilter.FilterAsync(
            selectedToolKeys,
            interaction.ToolNames,
            _toolDefinitions.GetSelectableTools().Keys,
            tool => user is null ? Task.FromResult(false) : _toolAccessEvaluator.IsAuthorizedAsync(user, tool))];

        activity.Interaction = interaction;

        return await EditAsync(activity, context);
    }
}
