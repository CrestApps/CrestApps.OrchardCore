using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Renders the metadata-driven model parameter editor for the <em>utility</em> deployment on the AI profile
/// template editor and persists the selected values onto <see cref="AIDeploymentParametersMetadata.UtilityValues"/>.
/// Profiles created from the template inherit these values.
/// </summary>
internal sealed class AIProfileTemplateUtilityModelParametersDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _deploymentsAndInteractionsSource = LocalizationSource.Create<AIProfileTemplateUtilityModelParametersDisplayDriver>("Deployments and interactions");

    private const string BindingPrefix = "UtilityModelParameters";

    private readonly AIModelParameterViewService _viewService;

    internal readonly IStringLocalizer S;

    public AIProfileTemplateUtilityModelParametersDisplayDriver(
        AIModelParameterViewService viewService,
        IStringLocalizer<AIProfileTemplateUtilityModelParametersDisplayDriver> stringLocalizer)
    {
        _viewService = viewService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        // Model parameters belong to profile templates; a System Prompt template has no deployment to tune.
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        return Initialize<ModelParameterEditorViewModel>("AIModelParameters_Edit", async model =>
        {
            template.TryGet<AIDeploymentParametersMetadata>(out var metadata);

            var built = await _viewService.BuildAsync(metadata?.UtilityValues, "UtilityDeploymentName", "templateUtilityModelParameters", BindingPrefix);

            model.DeploymentFieldName = built.DeploymentFieldName;
            model.ElementPrefix = built.ElementPrefix;
            model.BindingPrefix = built.BindingPrefix;
            model.Parameters = built.Parameters;
            model.CapabilitiesJson = built.CapabilitiesJson;
            model.FeaturesJson = built.FeaturesJson;
        }).Location(l => l.Zone("Content", "2.5").Card(_deploymentsAndInteractionsSource, "2"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new ModelParameterEditorViewModel();

        await context.Updater.TryUpdateModelAsync(model, $"{Prefix}.{BindingPrefix}");

        var metadata = template.GetOrCreate<AIDeploymentParametersMetadata>();

        metadata.UtilityValues = (model.Values ?? [])
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Value))
            .ToDictionary(entry => entry.Key, entry => entry.Value.Trim(), StringComparer.OrdinalIgnoreCase);

        template.Put(metadata);

        return Edit(template, context);
    }
}
