using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// The permissions of projects.
/// </summary>
public static class ProjectsPermissions
{
    /// <summary>
    /// Lets a user create, change, schedule and close the projects they may see.
    /// </summary>
    public static readonly Permission ManageProjects = new("ManageProjects", LocalizationSource.Create("Manage projects", typeof(ProjectsPermissions)));

    /// <summary>
    /// Lets a user see every project.
    /// </summary>
    public static readonly Permission ViewAllProjects = new("ViewAllProjects", LocalizationSource.Create("View all projects", typeof(ProjectsPermissions)));

    /// <summary>
    /// Lets a user see the projects they manage or are on the team of, and work on their tasks.
    /// </summary>
    public static readonly Permission ViewOwnProjects = new("ViewOwnProjects", LocalizationSource.Create("View the projects one manages or is on the team of", typeof(ProjectsPermissions)), [ViewAllProjects, ManageProjects]);

    /// <summary>
    /// Lets a user manage project types and templates.
    /// </summary>
    public static readonly Permission ManageProjectTemplates = new("ManageProjectTemplates", LocalizationSource.Create("Manage project types and templates", typeof(ProjectsPermissions)));

    /// <summary>
    /// Lets a user approve or reject change orders on the projects they may see.
    /// </summary>
    public static readonly Permission ApproveChangeOrders = new("ApproveChangeOrders", LocalizationSource.Create("Approve change orders", typeof(ProjectsPermissions)), isSecurityCritical: true);

    /// <summary>
    /// Lets a user see the money of projects: budget amounts, costs, actuals and change order amounts.
    /// </summary>
    public static readonly Permission ViewProjectFinancials = new("ViewProjectFinancials", LocalizationSource.Create("View project budgets, costs and actuals", typeof(ProjectsPermissions)));
}
