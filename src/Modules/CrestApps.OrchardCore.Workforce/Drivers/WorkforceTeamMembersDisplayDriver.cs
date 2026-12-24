using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.Drivers;

/// <summary>
/// Shows a team's workers on the team editor. Workforce keeps team membership on its workers and gives it to Teams as an
/// <c>ITeamMemberProvider</c>; this card shows the same people, read only, with a link to each worker.
/// </summary>
internal sealed class WorkforceTeamMembersDisplayDriver : DisplayDriver<Team>
{
    private static readonly LocalizationSource _membersSource = LocalizationSource.Create<WorkforceTeamMembersDisplayDriver>("Members");

    private readonly IStaffMemberManager _workerManager;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public WorkforceTeamMembersDisplayDriver(
        IStaffMemberManager workerManager,
        IClock clock,
        IStringLocalizer<WorkforceTeamMembersDisplayDriver> stringLocalizer)
    {
        _workerManager = workerManager;
        _clock = clock;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Team team, BuildEditorContext context)
    {
        if (context.IsNew || string.IsNullOrEmpty(team.ItemId))
        {
            return null;
        }

        return Initialize<WorkforceTeamMembersViewModel>("WorkforceTeamMembers_Edit", async model =>
        {
            var today = DateOnly.FromDateTime(_clock.UtcNow);
            var workers = await _workerManager.ListByTeamAsync(team.ItemId, today);

            model.TeamId = team.ItemId;
            model.Members = [.. workers.Select(worker => new WorkforceTeamMemberRow(
                worker.ItemId,
                worker.DisplayName,
                worker.MembershipsOn(today).FirstOrDefault(membership => membership.TeamId == team.ItemId)?.Role.ToString(),
                !string.IsNullOrEmpty(worker.UserId)))];
        }).Location(l => l.Zone("Content", "6").Card(_membersSource, "60"));
    }
}
