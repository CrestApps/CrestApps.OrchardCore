using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.ThemeDesigner.Deployments;

internal sealed class AppearanceProfilesDeploymentSource : DeploymentSourceBase<AppearanceProfilesDeploymentStep>
{
    private readonly ThemeProfileStore _store;
    private readonly ThemeLayers _layers;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppearanceProfilesDeploymentSource"/> class.
    /// </summary>
    /// <param name="store">The profiles.</param>
    /// <param name="layers">The site's layers, or none while the feature that puts widgets in them is off.</param>
    public AppearanceProfilesDeploymentSource(ThemeProfileStore store, IEnumerable<ThemeLayers> layers)
    {
        _store = store;
        _layers = layers.FirstOrDefault();
    }

    protected override async Task ProcessAsync(AppearanceProfilesDeploymentStep step, DeploymentPlanResult result)
    {
        // A site that publishes a profile as it imports it shows visitors what they see here, not work that isn't finished.
        var published = step.PublishOnImport ? await _store.GetPublishedAsync() : null;

        var profiles = (await _store.ListAsync())
            .Select(profile => (Profile: profile, Items: profile.ProfileId == published?.ProfileId ? published.Content.Items : profile.Items))
            .ToArray();
        var exported = new JsonObject
        {
            ["name"] = ThemeDesignerConstants.RecipeStepName,
            ["Profiles"] = new JsonArray(profiles
                .Select(entry => (JsonNode)new JsonObject
                {
                    [nameof(ThemeProfile.ProfileId)] = entry.Profile.ProfileId,
                    [nameof(ThemeProfile.Name)] = entry.Profile.Name,
                    [nameof(ThemeProfile.Description)] = entry.Profile.Description,
                    ["Publish"] = entry.Profile.ProfileId == published?.ProfileId,
                    [nameof(ThemeProfile.Items)] = new JsonArray([.. entry.Items.Select(Export)]),
                    [nameof(ThemeProfile.StarterDesign)] = entry.Profile.StarterDesign is null ? null : CatalogDeploymentSerializer.Export(entry.Profile.StarterDesign),
                })
                .ToArray()),
        };

        // A widget only names its layer, which the receiving site may not have.
        if (_layers is not null && await _layers.ExportAsync(profiles.SelectMany(entry => entry.Items)) is { Count: > 0 } layers)
        {
            exported["Layers"] = layers;
        }

        result.Steps.Add(exported);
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
