using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Controllers;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Gathers what a project's page shows: the project, its tasks, and what the chosen tab and the viewer's rights add.
/// </summary>
public sealed class ProjectPageBuilder
{
    private readonly IProjectService _projects;
    private readonly IProjectTaskService _tasks;
    private readonly IProjectBudgetService _budgets;
    private readonly IChangeOrderService _changeOrders;
    private readonly IProjectAccessService _access;
    private readonly ICatalog<ProjectType> _types;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentManager _contentManager;
    private readonly UserManager<IUser> _userManager;

    public ProjectPageBuilder(
        IProjectService projects,
        IProjectTaskService tasks,
        IProjectBudgetService budgets,
        IChangeOrderService changeOrders,
        IProjectAccessService access,
        ICatalog<ProjectType> types,
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        UserManager<IUser> userManager)
    {
        _projects = projects;
        _tasks = tasks;
        _budgets = budgets;
        _changeOrders = changeOrders;
        _access = access;
        _types = types;
        _authorizationService = authorizationService;
        _contentManager = contentManager;
        _userManager = userManager;
    }

    /// <summary>
    /// Builds the page of a project the viewer may see.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="tab">The tab asked for, or <see langword="null"/> for the overview.</param>
    /// <param name="user">The viewer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<ProjectPageViewModel> BuildAsync(Project project, string tab, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var tasks = await _tasks.GetForProjectAsync(project.ItemId, cancellationToken);
        var model = new ProjectPageViewModel
        {
            Project = project,
            Tab = string.IsNullOrEmpty(tab) ? "overview" : tab.ToLowerInvariant(),
            Tasks = tasks,
            TaskList = new AdminListContext<ProjectTask> { Source = tasks },
            CanEdit = await _access.CanEditAsync(user, project, cancellationToken),
            CanViewFinancials = await _access.CanViewFinancialsAsync(user, project, cancellationToken),
            NextStatuses = ProjectLifecycleNames.Next(project.Status),
            UserNames = await UserNamesAsync([project.ManagerUserId, .. (project.Team ?? []).Select(member => member.UserId), .. tasks.Select(task => task.AssigneeUserId)]),
        };

        if (!string.IsNullOrEmpty(project.AccountId) && await _contentManager.GetAsync(project.AccountId, VersionOptions.Latest) is { } account)
        {
            model.AccountName = account.DisplayText;
        }

        if (!string.IsNullOrEmpty(project.TypeId) && await _types.FindByIdAsync(project.TypeId, cancellationToken) is { } type)
        {
            model.TypeName = type.Name;
        }

        if (project.Status == ProjectStatus.Completed)
        {
            model.CloseBlockers = await _projects.GetCloseBlockersAsync(project.ItemId, cancellationToken);
        }

        if (model.Tab == "budget" && model.CanViewFinancials)
        {
            model.Budget = await _budgets.GetSummaryAsync(project, cancellationToken);
        }

        // Whether the user may approve change orders doesn't depend on the tab asked for in the query string.
        model.CanApproveChangeOrders = await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ApproveChangeOrders);

        if (model.Tab == "changes")
        {
            model.ChangeOrderList = new AdminListContext<ChangeOrder> { Source = await _changeOrders.ListAsync(project.ItemId, cancellationToken) };
        }

        return model;
    }

    private async Task<IReadOnlyDictionary<string, string>> UserNamesAsync(IEnumerable<string> userIds)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var userId in userIds.Where(userId => !string.IsNullOrEmpty(userId)).Distinct(StringComparer.Ordinal))
        {
            if (await _userManager.FindByIdAsync(userId) is { } user)
            {
                names[userId] = user.UserName;
            }
        }

        return names;
    }
}
