using System.Globalization;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.ResourcePlanning.ViewModels;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Teams.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning.Controllers;

/// <summary>
/// The planning board under Workforce > Resource Planning: people by time as a heat map of utilization, the demand of
/// work roles nobody fills yet, and the filters.
/// </summary>
[Admin]
public sealed class ResourcePlanningController : Controller
{
    private readonly ResourcePlanningBoardService _board;
    private readonly IResourcePlanningAccessService _access;
    private readonly IWorkItemDirectory _workItems;
    private readonly ITeamManager _teams;
    private readonly ISkillManager _skills;
    private readonly ResourcePlanningLabels _labels;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningController"/> class.
    /// </summary>
    public ResourcePlanningController(
        ResourcePlanningBoardService board,
        IResourcePlanningAccessService access,
        IWorkItemDirectory workItems,
        ITeamManager teams,
        ISkillManager skills,
        ResourcePlanningLabels labels,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IClock clock)
    {
        _board = board;
        _access = access;
        _workItems = workItems;
        _teams = teams;
        _skills = skills;
        _labels = labels;
        _authorizationService = authorizationService;
        _localClock = localClock;
        _clock = clock;
    }

    /// <summary>
    /// Shows the planning board.
    /// </summary>
    /// <param name="options">The range and filters.</param>
    [Admin("resource-planning", "ResourcePlanningBoard")]
    public async Task<IActionResult> Index(ResourcePlanningBoardViewModel options)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is null)
        {
            return Forbid();
        }

        options ??= new ResourcePlanningBoardViewModel();

        var today = DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(_clock.UtcNow)).DateTime);
        var start = DateOnly.TryParseExact(options.Start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var chosen) ? chosen : today;
        var parent = (options.Parents ?? []).Select(value => RecordRef.TryParse(value, out var reference) ? reference : default).FirstOrDefault(reference => !reference.IsEmpty);
        var query = new BoardQuery
        {
            Start = ResourcePlanningBoardService.MondayOf(start),
            Weeks = options.Weeks,
            Granularity = options.Granularity,
            TeamId = NullIfEmpty(options.TeamId),
            SkillId = NullIfEmpty(options.SkillId),
            WorkRoleId = NullIfEmpty(options.WorkRoleId),
            AccountId = NullIfEmpty(options.AccountId),
            Parent = parent,
        };

        options.Board = await _board.BuildAsync(query, User, HttpContext.RequestAborted);
        options.Start = query.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        options.Weeks = query.Weeks;
        options.Parents = parent.IsEmpty ? [] : [parent.ToString()];
        options.CanBook = await _authorizationService.AuthorizeAsync(User, ResourcePlanningPermissions.ManageAllocations);
        options.Teams = [.. (await _teams.ListTreeAsync(HttpContext.RequestAborted))
            .Select(entry => new SelectListItem(new string(' ', entry.Depth * 2) + entry.Team.Name, entry.Team.ItemId, entry.Team.ItemId == query.TeamId))];
        options.Skills = [.. (await _skills.GetEnabledAsync(HttpContext.RequestAborted))
            .OrderBy(skill => skill.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(skill => new SelectListItem(skill.Name, skill.ItemId, skill.ItemId == query.SkillId))];
        options.WorkRoles = [.. (await _labels.RolesAsync(HttpContext.RequestAborted))
            .OrderBy(role => role.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(role => new SelectListItem(role.Value, role.Key, role.Key == query.WorkRoleId))];
        options.ParentKinds = _workItems.GetParentKinds();

        return View(options);
    }

    private static string NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value;
}
