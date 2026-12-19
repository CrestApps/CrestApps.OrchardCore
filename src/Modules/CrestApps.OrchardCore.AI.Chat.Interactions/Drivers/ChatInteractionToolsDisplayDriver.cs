using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Drivers;

internal sealed class ChatInteractionToolsDisplayDriver : DisplayDriver<ChatInteraction>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<ChatInteractionToolsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<ChatInteractionToolsDisplayDriver>("Agents and tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The tool definitions.</param>
    /// <param name="toolAccessEvaluator">The evaluator used to check tool access permissions.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ChatInteractionToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ChatInteraction interaction, BuildEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        // The editor lists the tools the user may pick, and shows the ones someone with more access chose without letting
        // the user change them.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);
        var ticked = AIToolPickerSelection.GetTicked(interaction.ToolNames, _toolDefinitions);
        var keptTools = AIToolPickerSelection.GetKeptEntries(interaction.ToolNames, accessibleTools.Keys, _toolDefinitions.GetSelectableToolNames(), _toolDefinitions);
        var unavailableTools = AIToolPickerSelection.GetUnavailableTools(interaction.ToolNames, _toolDefinitions);

        if (accessibleTools.Count == 0 && keptTools.Length == 0 && unavailableTools.Length == 0)
        {
            return null;
        }

        return Initialize<EditChatInteractionToolsViewModel>("ChatInteractionTools_Edit", model =>
        {
            model.KeptTools = keptTools;
            // The chat interaction saves through its hub, which posts only the ticked tools it lists, so the tools that
            // can't be picked at all are shown and always kept.
            model.UnavailableToolNames = unavailableTools;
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
        }).Location(l => l.Zone("Parameters", "7").Tab(_capabilitiesSource, "3").Card(_agentsAndToolsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ChatInteraction interaction, UpdateEditorContext context)
    {
        if (_toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var model = new EditChatInteractionToolsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A user changes only the tools they may pick; the ones someone with more access chose stay.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);

        interaction.ToolNames = [.. AIToolPickerSelection.MergeTools(
            model.GetSelectedToolNames(),
            interaction.ToolNames,
            accessibleTools.Keys,
            _toolDefinitions,
            mayRemoveUnavailable: false)];

        return Edit(interaction, context);
    }
}
