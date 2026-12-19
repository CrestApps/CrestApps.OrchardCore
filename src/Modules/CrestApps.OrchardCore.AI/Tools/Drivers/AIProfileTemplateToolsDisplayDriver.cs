using CrestApps.Core;
using CrestApps.Core.AI;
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

internal sealed class AIProfileTemplateToolsDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileTemplateToolsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<AIProfileTemplateToolsDisplayDriver>("Agents and tools");

    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateToolsDisplayDriver"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The AI tool definition options.</param>
    /// <param name="toolAccessEvaluator">The evaluator used to check tool access permissions.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service, to tell who may remove unavailable tools.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateToolsDisplayDriver(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AIProfileTemplateToolsDisplayDriver> stringLocalizer)
    {
        _toolDefinitions = toolDefinitions.Value;
        _toolAccessEvaluator = toolAccessEvaluator;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfileTemplate template, BuildEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile || _toolDefinitions.Tools.Count == 0)
        {
            return null;
        }

        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);
        var selectedNames = template.GetOrCreate<ProfileTemplateMetadata>().ToolNames ?? [];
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

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        // A user changes only the tools they may pick; the ones someone with more access chose stay.
        var user = _httpContextAccessor.HttpContext?.User;
        var accessibleTools = await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions);

        metadata.ToolNames = AIToolPickerSelection.MergeTools(
            model.GetSelectedToolNames(),
            metadata.ToolNames,
            accessibleTools.Keys,
            _toolDefinitions,
            await _authorizationService.MayRemoveUnavailableToolsAsync(user));

        template.Put(metadata);

        return Edit(template, context);
    }
}
