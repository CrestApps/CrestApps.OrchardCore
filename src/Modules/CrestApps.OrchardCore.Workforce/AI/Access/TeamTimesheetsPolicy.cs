using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may work with the timesheets, punch corrections and attendance of the teams they manage, as the Timesheets and
/// Attendance pages do. Changing a punch also needs the permission to edit punches, and a worker's time clock setup needs the
/// permission to manage workers instead.
/// </summary>
internal sealed class TeamTimesheetsPolicy : ManagedTeamsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TeamTimesheetsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamTimesheetsPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService, scopeService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ApproveTimesheets;

    /// <summary>
    /// Determines whether a user may pick the tools. The permission to approve timesheets or to manage workers is enough; the
    /// call asks for what it needs.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ApproveTimesheets) ||
            await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ManageWorkers);
    }

    /// <inheritdoc/>
    protected override async Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            GetWorkerTimeClockTool.ToolName => await AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.ManageWorkers),
            SaveTimesheetPunchTool.ToolName or RemoveTimesheetPunchTool.ToolName => await base.HasPermissionAsync(context) &&
                await AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.EditPunches),
            _ => await base.HasPermissionAsync(context),
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            ListTimesheetsTool.ToolName or ListAttendanceExceptionsTool.ToolName => await NamesOwnTeamAndWorkerAsync(context, scope, cancellationToken),
            PrepareTimesheetsTool.ToolName => await NamesOwnTeamAsync(context, scope, cancellationToken),
            GetTimesheetTool.ToolName when WorkforceAdminTools.Read(context.Arguments, "timesheetId") is null => await NamesOwnWorkersTimesheetAsync(context, scope, cancellationToken),
            GetTimesheetTool.ToolName or SaveTimesheetPunchTool.ToolName or RemoveTimesheetPunchTool.ToolName or AddTimesheetLineTool.ToolName or RemoveTimesheetLineTool.ToolName => await NamesOwnTimesheetAsync(context, scope, cancellationToken),
            DecideTimesheetTool.ToolName => await NamesOwnRecordsAsync(context, "timesheetIds", scope,
                async id => (await context.Services.GetRequiredService<ITimesheetService>().FindAsync(id, cancellationToken))?.TeamId),
            DecideAttendanceExceptionTool.ToolName => await NamesOwnRecordsAsync(context, "exceptionIds", scope,
                async id => (await context.Services.GetRequiredService<IAttendanceService>().FindByIdAsync(id, cancellationToken))?.TeamId),
            DecidePunchCorrectionTool.ToolName => await NamesOwnPunchCorrectionAsync(context, scope, cancellationToken),
            GetWorkerTimeClockTool.ToolName => await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken),
            _ => false,
        };
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            ListTimesheetsTool.ToolName or ListAttendanceExceptionsTool.ToolName => "The current user sees the timesheets and attendance of the teams they manage. Leave teamName out for all of those teams, or name one of them, and name only workers of those teams (workerId, or a workerName only one person has).",
            PrepareTimesheetsTool.ToolName => "Nothing was prepared: name a team the current user manages (teamName).",
            DecideAttendanceExceptionTool.ToolName => "Nothing was decided: the current user does not manage the team of every attendance exception with these IDs. Use listAttendanceExceptions with a team they manage to find the right ones.",
            DecidePunchCorrectionTool.ToolName => "Nothing was decided: the current user manages no team with a waiting punch correction that has this ID. Use getTimesheet to find the right one.",
            GetWorkerTimeClockTool.ToolName => "The current user manages no such worker. Name one worker of a team they manage by workerId, or by a workerName only one person has.",
            _ => "The current user manages no team with such a timesheet. Use listTimesheets with a team they manage to find the right one.",
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<string> GetRecordRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            SaveTimesheetPunchTool.ToolName or RemoveTimesheetPunchTool.ToolName or AddTimesheetLineTool.ToolName or RemoveTimesheetLineTool.ToolName => await GetOwnRecordRefusalAsync(context, [await GetTimesheetWorkerIdAsync(context, cancellationToken)], cancellationToken),
            DecideTimesheetTool.ToolName => await GetOwnRecordsRefusalAsync(context, "timesheetIds",
                async id => (await context.Services.GetRequiredService<ITimesheetService>().FindAsync(id, cancellationToken))?.WorkerId, cancellationToken),
            DecideAttendanceExceptionTool.ToolName => await GetOwnRecordsRefusalAsync(context, "exceptionIds",
                async id => (await context.Services.GetRequiredService<IAttendanceService>().FindByIdAsync(id, cancellationToken))?.WorkerId, cancellationToken),
            DecidePunchCorrectionTool.ToolName => await GetOwnRecordRefusalAsync(context, [(await FindPunchCorrectionAsync(context, cancellationToken))?.WorkerId], cancellationToken),
            _ => null,
        };
    }

    private static async Task<bool> NamesOwnTimesheetAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var (timesheet, _) = await TimeClockAdminTools.FindTimesheetAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "timesheetId"), cancellationToken);

        return scope.Covers(timesheet?.TeamId);
    }

    private async Task<bool> NamesOwnWorkersTimesheetAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(context.Services, context.Arguments, cancellationToken);

        if (worker is null || !await ScopeService.ManagesWorkerAsync(context.User, worker, cancellationToken))
        {
            return false;
        }

        var date = WorkforceAdminTools.ReadDate(context.Arguments, "date") ?? await WorkforceAdminTools.TodayAsync(context.Services);
        var (_, timesheets) = await context.Services.GetRequiredService<ITimesheetService>().PageAsync(new TimesheetQuery { WorkerId = worker.ItemId }, 0, 100, cancellationToken);

        // A worker who changed teams can have a timesheet of another team. Without one for that day the tool only says so.
        return timesheets
            .Where(timesheet => timesheet.PeriodStart <= date && date <= timesheet.PeriodEnd)
            .All(timesheet => scope.Covers(timesheet.TeamId));
    }

    private static async Task<bool> NamesOwnPunchCorrectionAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return scope.Covers((await FindPunchCorrectionAsync(context, cancellationToken))?.TeamId);
    }

    private static async Task<PunchCorrection> FindPunchCorrectionAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (WorkforceAdminTools.Read(context.Arguments, "correctionId") is not { } correctionId)
        {
            return null;
        }

        var waiting = await context.Services.GetRequiredService<IAttendanceService>().ListPendingCorrectionsAsync(null, null, cancellationToken);

        return waiting.FirstOrDefault(correction => correction.ItemId == correctionId);
    }

    private static async Task<string> GetTimesheetWorkerIdAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (timesheet, _) = await TimeClockAdminTools.FindTimesheetAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "timesheetId"), cancellationToken);

        return timesheet?.WorkerId;
    }
}
