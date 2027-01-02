using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Creates or updates project templates, matched by <c>ItemId</c>, else by <c>Name</c>.
/// </summary>
internal sealed class ProjectTemplatesRecipeStep : CatalogRecipeStep<ProjectTemplate>
{
    public const string EntriesName = "ProjectTemplates";

    public ProjectTemplatesRecipeStep(ICatalogManager<ProjectTemplate> manager)
        : base(ProjectsConstants.RecipeSteps.ProjectTemplates, EntriesName, manager)
    {
    }

    protected override async ValueTask<ProjectTemplate> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } template)
        {
            return template;
        }

        return data[nameof(ProjectTemplate.Name)] is JsonValue value && value.TryGetValue<string>(out var name)
            ? (await Manager.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            : null;
    }
}
