using CrestApps.Core;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Indexing.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Documents.Drivers;

/// <summary>
/// Display driver for the chat interaction index profile shape.
/// </summary>
public sealed class ChatInteractionIndexProfileDisplayDriver : DisplayDriver<IndexProfile>
{
    private static readonly LocalizationSource _embeddingSource = LocalizationSource.Create<ChatInteractionIndexProfileDisplayDriver>("Embedding");

    private readonly IAIDeploymentManager _deploymentManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionIndexProfileDisplayDriver"/> class.
    /// </summary>
    /// <param name="deploymentManager">The deployment manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionIndexProfileDisplayDriver(
        IAIDeploymentManager deploymentManager,
        IStringLocalizer<ChatInteractionIndexProfileDisplayDriver> stringLocalizer)
    {
        _deploymentManager = deploymentManager;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(IndexProfile indexProfile, BuildEditorContext context)
    {
        if (!CanHandle(indexProfile))
        {
            return null;
        }

        return Initialize<ChatInteractionIndexProfileViewModel>("ChatInteractionIndexProfile_Edit", async model =>
        {
            var metadata = IndexProfileEmbeddingMetadataAccessor.GetMetadata(indexProfile);
            var embeddingDeploymentName = metadata.GetEmbeddingDeploymentName();
            var selectedDeployment = string.IsNullOrWhiteSpace(embeddingDeploymentName)
                ? null
                : await _deploymentManager.FindByNameAsync(embeddingDeploymentName);
            var deployments = await _deploymentManager.GetAllBySlotAsync(AIDeploymentSlotNames.Embedding);

            model.EmbeddingDeploymentName = selectedDeployment?.Name ?? embeddingDeploymentName;
            model.EmbeddingDeployments = BuildEmbeddingDeploymentItems(deployments, model.EmbeddingDeploymentName);
        }).Location(l => l.Zone("Content", "3").Card(_embeddingSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(IndexProfile indexProfile, UpdateEditorContext context)
    {
        if (!CanHandle(indexProfile))
        {
            return null;
        }

        var model = new ChatInteractionIndexProfileViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrEmpty(model.EmbeddingDeploymentName))
        {
            context.Updater.ModelState.AddModelError(Prefix, S["Embedding deployment is required."]);
            return Edit(indexProfile, context);
        }

        var deployment = await _deploymentManager.FindByNameAsync(model.EmbeddingDeploymentName);

        // textEmbedding is opt-in, so a deployment that declares no capability metadata does not qualify.
        if (deployment == null ||
            !deployment.TryGet<AIDeploymentMetadata>(out var deploymentMetadata) ||
            !deploymentMetadata.SupportsFeature(AIDeploymentFeatureNames.TextEmbedding))
        {
            context.Updater.ModelState.AddModelError(Prefix, S["The selected embedding deployment could not be found."]);
            return Edit(indexProfile, context);
        }

        var metadata = IndexProfileEmbeddingMetadataAccessor.GetMetadata(indexProfile);
        metadata.SetEmbeddingDeploymentName(deployment.Name);

        IndexProfileEmbeddingMetadataAccessor.StoreMetadata(indexProfile, metadata);

        return Edit(indexProfile, context);
    }

    private static bool CanHandle(IndexProfile indexProfile)
    {
        return string.Equals(AIConstants.AIDocumentsIndexingTaskType, indexProfile.Type, StringComparison.OrdinalIgnoreCase);
    }

    private static List<SelectListItem> BuildEmbeddingDeploymentItems(IEnumerable<AIDeployment> deployments, string selectedDeploymentName)
    {
        var groups = new Dictionary<string, SelectListGroup>(StringComparer.OrdinalIgnoreCase);

        return deployments
            .OrderBy(deployment => deployment.GetConnectionDisplayName(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(deployment => deployment.Name, StringComparer.OrdinalIgnoreCase)
            .Select(deployment =>
            {
                SelectListGroup group = null;
                var groupKey = deployment.GetConnectionDisplayName();

                if (!string.IsNullOrWhiteSpace(groupKey) && !groups.TryGetValue(groupKey, out group))
                {
                    group = new SelectListGroup { Name = groupKey };
                    groups[groupKey] = group;
                }

                return new SelectListItem(GetDeploymentDisplayText(deployment), deployment.Name)
                {
                    Group = group,
                    Selected = string.Equals(deployment.Name, selectedDeploymentName, StringComparison.OrdinalIgnoreCase),
                };
            })
            .ToList();
    }

    private static string GetDeploymentDisplayText(AIDeployment deployment)
        => string.Equals(deployment.Name, deployment.ModelName, StringComparison.OrdinalIgnoreCase)
            ? deployment.Name
            : $"{deployment.Name} ({deployment.ModelName})";
}
