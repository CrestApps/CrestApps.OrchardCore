using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.ThemeDesigner.Deployments;

internal sealed class AppearanceProfilesDeploymentSource : DeploymentSourceBase<AppearanceProfilesDeploymentStep>
{
    private readonly ThemeProfileStore _store;

    public AppearanceProfilesDeploymentSource(ThemeProfileStore store)
    {
        _store = store;
    }

    protected override async Task ProcessAsync(AppearanceProfilesDeploymentStep step, DeploymentPlanResult result)
    {
        // A site that publishes a profile as it imports it shows visitors what they see here, not work that isn't finished.
        var published = step.PublishOnImport ? await _store.GetPublishedAsync() : null;

        result.Steps.Add(new JsonObject
        {
            ["name"] = ThemeDesignerConstants.RecipeStepName,
            ["Profiles"] = new JsonArray((await _store.ListAsync())
                .Select(profile => (JsonNode)new JsonObject
                {
                    [nameof(ThemeProfile.ProfileId)] = profile.ProfileId,
                    [nameof(ThemeProfile.Name)] = profile.Name,
                    [nameof(ThemeProfile.Description)] = profile.Description,
                    ["Publish"] = profile.ProfileId == published?.ProfileId,
                    [nameof(ThemeProfile.Items)] = new JsonArray((profile.ProfileId == published?.ProfileId ? published.Content.Items : profile.Items)
                        .Select(item => (JsonNode)Export(item))
                        .ToArray()),
                })
                .ToArray()),
        });
    }

    // Who changed an item, and what is served of it, is worked out again on the receiving site.
    private static JsonObject Export(ThemeProfileItem item)
    {
        var json = CatalogDeploymentSerializer.Export(item);

        json.Remove(nameof(ThemeProfileItem.ModifiedById));
        json.Remove(nameof(ThemeProfileItem.ModifiedBy));
        json.Remove(nameof(ThemeProfileItem.Revision));

        if (item.Resource is not null)
        {
            var resource = CatalogDeploymentSerializer.Export(item.Resource);
            resource.Remove(nameof(SiteResource.ServedContent));
            json[nameof(ThemeProfileItem.Resource)] = resource;
        }

        return json;
    }
}
