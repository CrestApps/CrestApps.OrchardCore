using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Drivers;

internal sealed class AIDeploymentDisplayDriver : DisplayDriver<AIDeployment>
{
    private readonly AIOptions _aiOptions;
    private readonly IAIProviderConnectionStore _connectionsStore;
    private readonly INamedSourceCatalog<AIDeployment> _deploymentsCatalog;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIDeploymentDisplayDriver"/> class.
    /// </summary>
    /// <param name="deploymentCatalog">The catalog for retrieving AI deployments by name.</param>
    /// <param name="connectionsStore">The catalog for retrieving AI provider connections by name and source.</param>
    /// <param name="aiOptions">The AI configuration options.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AIDeploymentDisplayDriver(
        INamedSourceCatalog<AIDeployment> deploymentCatalog,
        IAIProviderConnectionStore connectionsStore,
        IOptions<AIOptions> aiOptions,
        IStringLocalizer<AIDeploymentDisplayDriver> stringLocalizer)
    {
        _connectionsStore = connectionsStore;
        _aiOptions = aiOptions.Value;
        _deploymentsCatalog = deploymentCatalog;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AIDeployment deployment, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = deployment.Name?.ToLowerInvariant() ?? string.Empty;
        }

        var results = new List<IDisplayResult>();

        // A deployment defined in configuration is listed apart from the editable ones and cannot be selected,
        // edited or deleted.
        if (!deployment.IsReadOnly)
        {
            results.Add(View("AIDeployment_Checkbox_SummaryAdmin", deployment)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"));
            results.Add(View("AIDeployment_Buttons_SummaryAdmin", deployment).Location("Actions:5"));
        }

        results.Add(View("AIDeployment_Fields_SummaryAdmin", deployment)
            .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
            .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"));

        if (!string.Equals(deployment.Name, deployment.ModelName, StringComparison.OrdinalIgnoreCase))
        {
            results.Add(View("AIDeployment_Description_SummaryAdmin", deployment)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"));
        }

        results.Add(View("AIDeployment_DefaultTags_SummaryAdmin", deployment)
            .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
            .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"));
        results.Add(View("AIDeployment_DefaultMeta_SummaryAdmin", deployment)
            .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
            .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5"));

        return CombineAsync(results);
    }

    public override IDisplayResult Edit(AIDeployment deployment, BuildEditorContext context)
    {
        var results = new List<IDisplayResult>
        {
            Initialize<EditDeploymentViewModel>("AIDeploymentFields_Edit", model =>
            {
                model.Name = deployment.Name;
                model.ModelName = deployment.ModelName;
                model.IsNew = context.IsNew;
            }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
        };

        if (!HasContainedConnection(deployment.ClientName))
        {
            results.Add(Initialize<EditDeploymentConnectionViewModel>("AIDeploymentConnectionName_Edit", async model =>
            {
                await PopulateConnectionEditorAsync(model, deployment);
            }).Location(l => l.Zone("Content", "5").Card(CommonLocalizationSources.General, "10")));
        }

        return Combine(results.ToArray());
    }

    public override async Task<IDisplayResult> UpdateAsync(AIDeployment deployment, UpdateEditorContext context)
    {
        var model = new EditDeploymentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (context.IsNew)
        {
            var name = model.Name?.Trim();

            if (string.IsNullOrEmpty(name))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["Name is required."]);
            }

            deployment.Name = name;
        }

        var modelName = model.ModelName?.Trim();

        if (string.IsNullOrEmpty(modelName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ModelName), S["Model name is required."]);
        }
        else
        {
            deployment.ModelName = modelName;
        }

        if (HasContainedConnection(deployment.ClientName))
        {
            // Contained-connection providers manage their own connection parameters
            // in the deployment's Properties via their own display driver.
            deployment.ConnectionName = null;
        }
        else
        {
            var connectionModel = new EditDeploymentConnectionViewModel();
            await context.Updater.TryUpdateModelAsync(connectionModel, Prefix);

            var connections = await _connectionsStore.GetAsync(deployment.ClientName);

            if (connections.Count == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(connectionModel.ConnectionName), S["There are no configured connection for the client name: {0}.", deployment.ClientName]);
            }
            else
            {
                if (string.IsNullOrEmpty(connectionModel.ConnectionName))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(connectionModel.ConnectionName), S["Connection name is required."]);
                }
                else
                {
                    var connection = await _connectionsStore.FindByConnectionNameAsync(deployment.ClientName, connectionModel.ConnectionName);

                    if (connection is null)
                    {
                        context.Updater.ModelState.AddModelError(Prefix, nameof(connectionModel.ConnectionName), S["Invalid connection name provided."]);
                    }
                    else
                    {
                        deployment.ConnectionName = string.IsNullOrWhiteSpace(connection.Name)
                            ? connection.ItemId
                            : connection.Name;
                    }
                }
            }
        }

        var anotherExists = (await _deploymentsCatalog.GetAllAsync())
            .Any(d =>
        d.ItemId != deployment.ItemId &&
            d.Name.Equals(deployment.Name, StringComparison.OrdinalIgnoreCase));

        if (anotherExists)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["A deployment with the specified technical name already exists."]);
        }

        return Edit(deployment, context);
    }

    private async Task PopulateConnectionEditorAsync(EditDeploymentConnectionViewModel model, AIDeployment deployment)
    {
        var selectedConnection = string.IsNullOrWhiteSpace(deployment.ConnectionName)
            ? null
            : await _connectionsStore.FindByConnectionNameAsync(deployment.ClientName, deployment.ConnectionName);
        var connections = await _connectionsStore.GetAsync(deployment.ClientName);

        model.ConnectionName = selectedConnection?.ItemId ?? deployment.ConnectionName;
        model.Connections = connections
            .OrderBy(connection => connection.GetDisplayName(), StringComparer.OrdinalIgnoreCase)
            .Select(connection => new SelectListItem(connection.GetDisplayName(), connection.ItemId))
            .ToArray();

        if (string.IsNullOrEmpty(model.ConnectionName) && model.Connections.Count == 1)
        {
            model.ConnectionName = model.Connections[0].Value;
        }
    }

    private static bool IsCascadedRealtime(AIDeployment deployment)
        => string.Equals(deployment.ClientName, AIConstants.CascadedRealtimeClientName, StringComparison.OrdinalIgnoreCase);

    private bool HasContainedConnection(string providerName)
        => _aiOptions.Deployments.TryGetValue(providerName, out var entry) && entry.UseContainedConnection;
}
