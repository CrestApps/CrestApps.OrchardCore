using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Recipes;

/// <summary>
/// Creates and updates appearance profiles, and publishes the one that says so.
/// </summary>
internal sealed class AppearanceProfilesStep : NamedRecipeStepHandler
{
    private readonly ThemeProfileImporter _importer;

    public AppearanceProfilesStep(ThemeProfileImporter importer)
        : base(ThemeDesignerConstants.RecipeStepName)
    {
        _importer = importer;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var step = context.Step.ToObject<StepModel>();

        foreach (var profile in step?.Profiles ?? [])
        {
            var result = await _importer.ImportAsync(
                new ThemeProfile
                {
                    ProfileId = profile.ProfileId,
                    Name = profile.Name,
                    Description = profile.Description,
                    Items = profile.Items ?? [],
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
        public ProfileModel[] Profiles { get; set; }
    }

    private sealed class ProfileModel
    {
        public string ProfileId { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public bool Publish { get; set; }

        public List<ThemeProfileItem> Items { get; set; }
    }
}
