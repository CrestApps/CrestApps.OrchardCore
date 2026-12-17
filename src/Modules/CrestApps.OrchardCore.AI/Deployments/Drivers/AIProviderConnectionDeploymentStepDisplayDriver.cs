using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.AI.Deployments.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Deployments.Drivers;

internal sealed class AIProviderConnectionDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, AIProviderConnectionDeploymentStep>
{
    private static readonly LocalizationSource _aIProviderConnectionsSource = LocalizationSource.Create<AIProviderConnectionDeploymentStepDisplayDriver>("AI provider connections");

    private readonly INamedCatalog<AIProviderConnection> _connectionsCatalog;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProviderConnectionDeploymentStepDisplayDriver"/> class.
    /// </summary>
    /// <param name="connectionsCatalog">The connections catalog.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProviderConnectionDeploymentStepDisplayDriver(
        INamedCatalog<AIProviderConnection> connectionsCatalog,
        IStringLocalizer<AIProviderConnectionDeploymentStepDisplayDriver> stringLocalizer)
    {
        _connectionsCatalog = connectionsCatalog;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AIProviderConnectionDeploymentStep step, BuildDisplayContext context)
    {
        return
        CombineAsync(
            View("AIProviderConnectionDeploymentStep_Summary", step).Location("Summary", "Content"),
        View("AIProviderConnectionDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content")
        );
    }

    public override IDisplayResult Edit(AIProviderConnectionDeploymentStep step, BuildEditorContext context)
    {
        return Initialize<AIProviderConnectionDeploymentStepViewModel>("AIProviderConnectionDeploymentStep_Fields_Edit", async model =>
        {
            model.IncludeAll = step.IncludeAll;
            model.Connections = (await _connectionsCatalog.GetAllAsync()).Select(x => new AIProviderConnectionEntryViewModel
            {
                ItemId = x.ItemId,
                DisplayText = x.DisplayText,
                IsSelected = step.ConnectionIds?.Contains(x.ItemId) ?? false
            }).OrderBy(x => x.DisplayText)
        .ToArray();
        }).Location(l => l.Zone("Content", "1").Card(_aIProviderConnectionsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProviderConnectionDeploymentStep step, UpdateEditorContext context)
    {
        var model = new AIProviderConnectionDeploymentStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix,
        p => p.IncludeAll,
        p => p.Connections);

        if (model.IncludeAll)
        {
            step.IncludeAll = true;
            step.ConnectionIds = [];
        }
        else
        {
            if (model.Connections == null || model.Connections.Length == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Connections), S["At least one connection is required."]);
            }

            step.IncludeAll = false;
            step.ConnectionIds = model.Connections.Where(x => x.IsSelected).Select(x => x.ItemId).ToArray();
        }

        return Edit(step, context);
    }
}
