using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Deployments;

internal sealed class AppearanceProfilesDeploymentStepDriver : DisplayDriver<DeploymentStep, AppearanceProfilesDeploymentStep>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<AppearanceProfilesDeploymentStepDriver>("Appearance profiles");

    public override Task<IDisplayResult> DisplayAsync(AppearanceProfilesDeploymentStep step, BuildDisplayContext context)
        => CombineAsync(
            View("AppearanceProfilesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("AppearanceProfilesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(AppearanceProfilesDeploymentStep step, BuildEditorContext context)
        => Initialize<AppearanceProfilesDeploymentStepViewModel>("AppearanceProfilesDeploymentStep_Fields_Edit", model => model.PublishOnImport = step.PublishOnImport)
            .Location(l => l.Zone("Content", "1").Card(_cardSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(AppearanceProfilesDeploymentStep step, UpdateEditorContext context)
    {
        var model = new AppearanceProfilesDeploymentStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        step.PublishOnImport = model.PublishOnImport;

        return Edit(step, context);
    }
}
