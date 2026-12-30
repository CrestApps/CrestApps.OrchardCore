using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Recipes;

/// <summary>
/// Creates and updates appearance profiles, adds the layers of their widgets the site doesn't have, and publishes the profile
/// that says so.
/// </summary>
internal sealed class AppearanceProfilesStep : NamedRecipeStepHandler
{
    private readonly ThemeProfileImporter _importer;
    private readonly ThemeLayers _layers;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppearanceProfilesStep"/> class.
    /// </summary>
    /// <param name="importer">Creates and updates the profiles.</param>
    /// <param name="layers">The site's layers, or none while the feature that puts widgets in them is off.</param>
    /// <param name="logger">The logger.</param>
    public AppearanceProfilesStep(ThemeProfileImporter importer, IEnumerable<ThemeLayers> layers, ILogger<AppearanceProfilesStep> logger)
        : base(ThemeDesignerConstants.RecipeStepName)
    {
        _importer = importer;
        _layers = layers.FirstOrDefault();
        _logger = logger;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var step = context.Step.ToObject<StepModel>();

        // The layers first, so the widgets find theirs.
        if (step?.Layers is { Count: > 0 } layers)
        {
            if (_layers is null)
            {
                _logger.LogWarning("The layers of the appearance profiles aren't imported, because the feature '{Feature}' is off.", ThemeDesignerConstants.Features.Layers);
            }
            else
            {
                foreach (var error in await _layers.ImportAsync(layers))
                {
                    context.Errors.Add(error);
                }
            }
        }

        foreach (var profile in step?.Profiles ?? [])
        {
            var result = await _importer.ImportAsync(
                new ThemeProfile
                {
                    ProfileId = profile.ProfileId,
                    Name = profile.Name,
                    Description = profile.Description,
                    Items = profile.Items ?? [],
                    StarterDesign = profile.StarterDesign,
                },
                profile.Publish);

            foreach (var error in result.Errors)
            {
                context.Errors.Add(error);
            }
        }
    }

    private sealed class StepModel
    {
        public JsonArray Layers { get; set; }

        public ProfileModel[] Profiles { get; set; }
    }

    private sealed class ProfileModel
    {
        public string ProfileId { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public bool Publish { get; set; }

        public List<ThemeProfileItem> Items { get; set; }

        public ThemeProfileStarterDesign StarterDesign { get; set; }
    }
}
