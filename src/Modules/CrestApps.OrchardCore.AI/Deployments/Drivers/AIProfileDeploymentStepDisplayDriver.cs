using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.AI.Deployments.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Deployments.Drivers;

internal sealed class AIProfileDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, AIProfileDeploymentStep>
{
    private static readonly LocalizationSource _aIProfilesSource = LocalizationSource.Create<AIProfileDeploymentStepDisplayDriver>("AI profiles");

    private readonly IAIProfileStore _profileStore;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileDeploymentStepDisplayDriver"/> class.
    /// </summary>
    /// <param name="profileStore">The profile store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileDeploymentStepDisplayDriver(
        IAIProfileStore profileStore,
        IStringLocalizer<AIProfileDeploymentStepDisplayDriver> stringLocalizer)
    {
        _profileStore = profileStore;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AIProfileDeploymentStep step, BuildDisplayContext context)
    {
        return
        CombineAsync(
            View("AIProfileDeploymentStep_Summary", step).Location("Summary", "Content"),
        View("AIProfileDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content")
        );
    }

    public override IDisplayResult Edit(AIProfileDeploymentStep step, BuildEditorContext context)
    {
        return Initialize<AIProfileDeploymentStepViewModel>("AIProfileDeploymentStep_Fields_Edit", async model =>
        {
            model.IncludeAll = step.IncludeAll;
            model.ProfileNames = step.ProfileNames;
            model.AllProfileNames = (await _profileStore.GetAllAsync()).Select(x => x.Name).Order().ToArray();
        }).Location(l => l.Zone("Content", "1").Card(_aIProfilesSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileDeploymentStep step, UpdateEditorContext context)
    {
        var model = new AIProfileDeploymentStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix,
        p => p.IncludeAll,
        p => p.ProfileNames);

        if (model.IncludeAll)
        {
            step.IncludeAll = true;
            step.ProfileNames = [];
        }
        else
        {
            if (model.ProfileNames == null || model.ProfileNames.Length == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProfileNames), S["At least one profile name is required."]);
            }

            step.IncludeAll = false;
            step.ProfileNames = model.ProfileNames;
        }

        return Edit(step, context);
    }
}
