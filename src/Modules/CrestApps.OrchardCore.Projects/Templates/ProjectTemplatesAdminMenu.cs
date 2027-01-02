using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Adds Project Templates to the Projects menu.
/// </summary>
public sealed class ProjectTemplatesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplatesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProjectTemplatesAdminMenu(IStringLocalizer<ProjectTemplatesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Projects"], projects => projects
            .Add(S["Project templates"], S["Project templates"].PrefixPosition("9"), templates => templates
                .Id("projectTemplates")
                .Action("Index", "ProjectTemplates", ProjectsConstants.Features.Projects)
                .Permission(ProjectsPermissions.ManageProjectTemplates)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
