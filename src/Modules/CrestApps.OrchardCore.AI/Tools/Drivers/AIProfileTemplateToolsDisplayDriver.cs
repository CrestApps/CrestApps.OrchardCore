using CrestApps.OrchardCore.AI.Core;
using CrestApps.Core;
using CrestApps.Core.AI;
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

internal sealed class AIProfileTemplateToolsDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileTemplateToolsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<AIProfileTemplateToolsDisplayDriver>("Agents and tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The AI tool definition options.</param>
    /// <param name="toolAccessEvaluator">The evaluator used to check tool access permissions.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileTemplateToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfileTemplate template, BuildEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile || _toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var user = _httpContextAccessor.HttpContext.User;
        var accessibleTools = new Dictionary<string, AIToolDefinitionEntry>();

        foreach (var tool in _toolDefinitions.GetSelectableTools())
        {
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
            var metadata = template.GetOrCreate<ProfileTemplateMetadata>();
            var selectedNames = metadata.ToolNames ?? [];

            model.Tools = accessibleTools
            .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"])
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
            {
                ItemId = entry.Key,
                DisplayText = entry.Value.Title,
                Description = entry.Value.Description,
                IsSelected = selectedNames.Contains(entry.Key),
            }).OrderBy(entry => entry.DisplayText).ToArray());
        }).Location(l => l.Zone("Content", "7").Tab(_capabilitiesSource, "8").Card(_agentsAndToolsSource, "10"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile || _toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var model = new EditProfileToolsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var selectedToolKeys = model.GetSelectedToolNames();

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        // Filtered on save as on render; tools already on the template that the user can't see are kept.
        metadata.ToolNames = await AIToolSelectionFilter.FilterAsync(
            selectedToolKeys,
            metadata.ToolNames,
            _toolDefinitions.GetSelectableTools().Keys,
            tool => _toolAccessEvaluator.IsAuthorizedAsync(_httpContextAccessor.HttpContext?.User, tool));

        template.Put(metadata);

        return await EditAsync(template, context);
    }
}
