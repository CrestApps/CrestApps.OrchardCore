using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.AI.Workflows.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.AI.Workflows.Drivers;

/// <summary>
/// Display driver that contributes the orchestrator and deployment selection to the
/// <see cref="AICompletionWithConfigTask"/> workflow activity Settings tab.
/// </summary>
public sealed class AICompletionWithConfigConnectionDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _contentSource = LocalizationSource.Create<AICompletionWithConfigConnectionDisplayDriver>("Content");
    private static readonly LocalizationSource _modelSource = LocalizationSource.Create<AICompletionWithConfigConnectionDisplayDriver>("Model");

    private readonly IAIDeploymentManager _deploymentManager;
    private readonly OrchestratorOptions _orchestratorOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigConnectionDisplayDriver"/> class.
    /// </summary>
    /// <param name="deploymentManager">The AI deployment manager for resolving deployments.</param>
    /// <param name="orchestratorOptions">The orchestrator options.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AICompletionWithConfigConnectionDisplayDriver(
        IAIDeploymentManager deploymentManager,
        IOptions<OrchestratorOptions> orchestratorOptions,
        IStringLocalizer<AICompletionWithConfigConnectionDisplayDriver> stringLocalizer)
    {
        _deploymentManager = deploymentManager;
        _orchestratorOptions = orchestratorOptions.Value;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AICompletionWithConfigTask activity, BuildEditorContext context)
    {
        return Initialize<AICompletionWithConfigConnectionViewModel>("AICompletionWithConfigConnection_Edit", async model =>
        {
            var interaction = activity.Interaction;

            model.OrchestratorName = interaction.OrchestratorName;
            model.ChatDeploymentName = interaction.ChatDeploymentName;
            model.UtilityDeploymentName = interaction.UtilityDeploymentName;

            var orchestrators = _orchestratorOptions.GetOrchestratorDescriptors();

            if (orchestrators.Count > 1)
            {
                model.Orchestrators = orchestrators
                    .Select(x => new SelectListItem(x.Value.Title ?? x.Key, x.Key))
                    .ToArray();
            }

            model.ChatDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Chat);
            model.UtilityDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Utility);
        }).Location(l => l.Zone("Content", "2").Tab(_contentSource, "1").Card(_modelSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AICompletionWithConfigTask activity, UpdateEditorContext context)
    {
        var model = new AICompletionWithConfigConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var interaction = activity.Interaction;

        interaction.OrchestratorName = model.OrchestratorName;
        interaction.ChatDeploymentName = model.ChatDeploymentName;
        interaction.UtilityDeploymentName = model.UtilityDeploymentName;

        activity.Interaction = interaction;

        return Edit(activity, context);
    }

}
