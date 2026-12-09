using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.Environment.Shell;

using CrestApps.OrchardCore.Workforce.Controllers;

namespace CrestApps.OrchardCore.Workforce.Services;

/// <summary>
/// Builds the same checklist for the Get Started page and the workforce setup agent.
/// </summary>
public sealed class WorkforceSetupChecklist(
    IServiceProvider services,
    IShellFeaturesManager featuresManager,
    ITeamManager teamManager,
    IStaffMemberManager workerManager,
    IStringLocalizer<WorkforceSetupController> localizer)
{
    internal readonly IStringLocalizer S = localizer;

    public async Task<WorkforceSetupViewModel> BuildAsync(IUrlHelper urlHelper, CancellationToken cancellationToken)
    {
        var features = (await featuresManager.GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
        var teams = await teamManager.GetAllAsync(cancellationToken);
        var (workerCount, _) = await workerManager.SearchAsync(new StaffQuery(), 0, 1, cancellationToken);
        var (linked, _) = await workerManager.SearchAsync(new StaffQuery { HasUser = true }, 0, 1, cancellationToken);
        var model = new WorkforceSetupViewModel { HasRecipes = features.Contains("OrchardCore.Recipes") };

        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Build the team tree"],
            Description = S["Regions, sites, departments and teams. Managers of a team also manage the teams under it, and each team gets a Workforce calendar."],
            Status = S["Teams: {0}", teams.Count()],
            Done = teams.Any(),
            Action = S["Teams"],
            Url = urlHelper?.Action("Index", "Teams", new { area = TeamsConstants.Features.Teams }),
        });
        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Add workers"],
            Description = S["The people who work, with their teams and roles. Link a worker to a user account so they can use My Work."],
            Status = S["Workers: {0} · Linked to a user: {1}", workerCount, linked],
            Done = workerCount > 0,
            Action = S["Staff"],
            Url = urlHelper?.Action("Index", "Staff", new { area = StaffConstants.Features.Staff }),
        });

        await AddAsync(urlHelper, model, features, WorkforceConstants.Features.ShiftPlanning, S["Plan shifts"], S["Shift templates, then a schedule for a team: draft it, fill it automatically, check coverage and publish it."], async () =>
        {
            var templates = await services.GetRequiredService<IShiftTemplateManager>().GetAllAsync(cancellationToken);
            var (periods, _) = await services.GetRequiredService<ISchedulePlanningService>().ListPeriodsAsync(null, 0, 1, cancellationToken);

            return (S["Shift templates: {0} · Schedules: {1}", templates.Count(), periods], templates.Any() && periods > 0, S["Schedules"], urlHelper?.Action("Index", "Schedules"));
        });

        await AddAsync(urlHelper, model, features, WorkforceConstants.Features.TimeOff, S["Set up time off"], S["The kinds of time off, the policies that accrue them to teams, and allotments that limit how many are off at once."], async () =>
        {
            var types = await services.GetRequiredService<ITimeOffTypeManager>().GetAllAsync(cancellationToken);
            var policies = await services.GetRequiredService<ITimeOffPolicyManager>().GetAllAsync(cancellationToken);

            return (S["Types: {0} · Policies: {1}", types.Count(), policies.Count()], types.Any() && policies.Any(), S["Time-Off Policies"], urlHelper?.Action("Index", "TimeOffPolicies"));
        });

        await AddAsync(urlHelper, model, features, WorkforceConstants.Features.LaborRules, S["Choose labor rules"], S["Rule sets for the limits your teams follow, such as hours a week or rest between shifts. Schedules are checked before they are published."], async () =>
        {
            var sets = await services.GetRequiredService<ILaborRuleSetManager>().GetAllAsync(cancellationToken);

            return (S["Rule sets: {0}", sets.Count()], sets.Any(), S["Labor Rules"], urlHelper?.Action("Index", "LaborRuleSets"));
        });

        await AddAsync(urlHelper, model, features, WorkforceConstants.Features.TimeClock, S["Turn on the time clock"], S["A pay schedule (Payroll > Management), a time clock policy, and the teams that use it. Workers then clock in from My Work or a kiosk."], async () =>
        {
            var calendars = await services.GetRequiredService<IPayScheduleManager>().GetAllAsync(cancellationToken);
            var policies = await services.GetRequiredService<ITimeClockPolicyManager>().GetAllAsync(cancellationToken);
            var clocked = teams.Count(team => !string.IsNullOrEmpty(team.GetWorkforceSettings().TimeClockPolicyId));

            return (S["Pay schedules: {0} · Policies: {1} · Teams with a policy: {2}", calendars.Count(), policies.Count(), clocked], calendars.Any() && policies.Any() && clocked > 0, S["Time Clock Policies"], urlHelper?.Action("Index", "TimeClockPolicies"));
        });

        model.Steps.Add(new WorkforceSetupStep
        {
            Title = S["Open My Work"],
            Description = S["The workers' own site, which can be installed like an app: their schedule, time off, shifts, timesheet and notifications."],
            Status = features.Contains(WorkforceConstants.Features.Portal) ? S["On"] : S["Off"],
            Done = features.Contains(WorkforceConstants.Features.Portal) && linked > 0,
            FeatureOff = !features.Contains(WorkforceConstants.Features.Portal),
            Action = S["Open My Work"],
            Url = urlHelper?.Content("~/Admin/my-work"),
        });

        return model;
    }

    private async Task AddAsync(IUrlHelper urlHelper, WorkforceSetupViewModel model, HashSet<string> features, string feature, string title, string description, Func<Task<(string Status, bool Done, string Action, string Url)>> check)
    {
        if (!features.Contains(feature))
        {
            model.Steps.Add(new WorkforceSetupStep { Title = title, Description = description, FeatureOff = true, Action = S["Features"], Url = urlHelper?.Content("~/Admin/Features?search=Workforce") });

            return;
        }

        var (status, done, action, url) = await check();

        model.Steps.Add(new WorkforceSetupStep { Title = title, Description = description, Status = status, Done = done, Action = action, Url = url });
    }
}
