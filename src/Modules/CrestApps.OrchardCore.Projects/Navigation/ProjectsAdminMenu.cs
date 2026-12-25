using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Projects.Navigation;

/// <summary>
/// Adds the Projects menu: a work area of its own, like Service Desk (decision D-16), with the projects and, for those
/// who manage them, the project types.
/// </summary>
public sealed class ProjectsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProjectsAdminMenu(IStringLocalizer<ProjectsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Projects"], S["Projects"].PrefixPosition("6"), projects => projects
            .AddClass("projects")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-diagram-project")
            .Id("projects")
            .Add(S["All projects"], S["All projects"].PrefixPosition("1"), list => list
                .Id("projectsList")
                .Action("Index", "Projects", ProjectsConstants.Features.Projects)
                .Permission(ProjectsPermissions.ViewOwnProjects)
                .LocalNav())
            .Add(S["Project types"], S["Project types"].PrefixPosition("8"), types => types
                .Id("projectTypes")
                .Action("Index", "ProjectTypes", ProjectsConstants.Features.Projects)
                .Permission(ProjectsPermissions.ManageProjectTemplates)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
