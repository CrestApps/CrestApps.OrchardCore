using OrchardCore.Data.Migration;
using OrchardCore.Recipes;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Theming.Migrations;

/// <summary>
/// Adds the built-in color schemes.
/// </summary>
internal sealed class ThemeSchemeMigrations : DataMigration
{
    private readonly IRecipeMigrator _recipeMigrator;

    public ThemeSchemeMigrations(IRecipeMigrator recipeMigrator)
    {
        _recipeMigrator = recipeMigrator;
    }

    public async Task<int> CreateAsync()
    {
        await _recipeMigrator.ExecuteAsync($"theme-schemes{RecipesConstants.RecipeExtension}", this);

        return 1;
    }
}
