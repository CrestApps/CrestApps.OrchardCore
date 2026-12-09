using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Drivers;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs.Controllers;

/// <summary>
/// The required learning of the people who report to the signed-in manager, directly or not. It shows states and due
/// dates only, never answers or attempts.
/// </summary>
[Feature(ProgramsConstants.Features.TeamLearning)]
public sealed class TeamLearningController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly TeamLearningReader _reader;
    private readonly ILocalClock _localClock;

    public TeamLearningController(
        IAuthorizationService authorizationService,
        TeamLearningReader reader,
        ILocalClock localClock)
    {
        _authorizationService = authorizationService;
        _reader = reader;
        _localClock = localClock;
    }

    /// <summary>
    /// Lists the team and their required learning.
    /// </summary>
    [HttpGet]
    [Admin("learning/team", "TeamLearning")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ViewTeamLearning))
        {
            return Forbid();
        }

        var report = await _reader.ReadAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);
        var rows = new List<TeamLearningRow>();

        foreach (var member in report.Members)
        {
            var items = new List<TeamLearningItem>();

            foreach (var item in member.Items)
            {
                items.Add(new TeamLearningItem { Name = item.Name, State = item.Assignment.State, Due = await ProgramsDates.FormatAsync(_localClock, item.Assignment.DueUtc) });
            }

            rows.Add(new TeamLearningRow
            {
                UserId = member.UserId,
                Name = member.Name,
                JobTitle = member.JobTitle,
                Items = items,
            });
        }

        return View(new TeamLearningViewModel
        {
            IsManager = report.IsManager,
            List = new AdminListContext<TeamLearningRow> { Source = rows },
        });
    }
}
