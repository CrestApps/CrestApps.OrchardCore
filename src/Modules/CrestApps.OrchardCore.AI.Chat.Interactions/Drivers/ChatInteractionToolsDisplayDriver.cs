using CrestApps.OrchardCore.AI.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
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

        return Initialize<EditChatInteractionToolsViewModel>("ChatInteractionTools_Edit", model =>
        {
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

        var selectedToolKeys = model.GetSelectedToolNames();

        // Filtered on save as on render; tools already on the interaction that the user can't see are kept.
        interaction.ToolNames = [.. await AIToolSelectionFilter.FilterAsync(
            selectedToolKeys,
            interaction.ToolNames,
            _toolDefinitions.GetSelectableTools().Keys,
            tool => _toolAccessEvaluator.IsAuthorizedAsync(_httpContextAccessor.HttpContext?.User, tool))];

        return await EditAsync(interaction, context);
    }
}
