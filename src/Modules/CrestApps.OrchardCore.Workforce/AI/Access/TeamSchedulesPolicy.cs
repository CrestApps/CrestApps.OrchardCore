using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may plan the shift schedules of the teams they manage, as the Shift Schedules pages do. Publishing one needs the
/// permission to publish, and publishing despite labor rules that need an override also the one to override them. A published
/// shift that has started or ended is changed only with its own permission, so a day's adherence can't be rewritten before
/// it is saved.
/// </summary>
internal sealed class TeamSchedulesPolicy : ManagedTeamsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TeamSchedulesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamSchedulesPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService, scopeService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ManageSchedules;

    /// <inheritdoc/>
    protected override async Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        if (context.ToolName != PublishShiftScheduleTool.ToolName)
        {
            return await base.HasPermissionAsync(context);
        }

        return await AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.PublishSchedules) &&
            (WorkforceAdminTools.Read(context.Arguments, "overrideReason") is null ||
                await AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.OverrideLaborRules));
    }

    /// <inheritdoc/>
    protected override async ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        if (context.ToolName is ListShiftSchedulesTool.ToolName or CreateShiftScheduleTool.ToolName)
        {
            return await NamesOwnTeamAsync(context, scope, cancellationToken);
        }

        var (period, _, _) = await ShiftScheduleToolSupport.FindPeriodAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "scheduleId"), cancellationToken);

        // Whoever gets a shift must be somebody the caller manages too.
        return scope.Covers(period?.TeamId) &&
            (!GivesShiftToWorker(context) || await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            ListShiftSchedulesTool.ToolName or CreateShiftScheduleTool.ToolName => "The current user plans the schedules of the teams they manage. Name one of those teams (teamName).",
            SaveDraftShiftTool.ToolName or ChangePublishedShiftTool.ToolName => "Nothing was changed: the current user must manage the team of the schedule and the worker the shift is for. Use listShiftSchedules with a team they manage to find the schedule, and name one worker of their teams by workerId, or by a workerName only one person has.",
            _ => "The current user manages no team with such a schedule. Use listShiftSchedules with a team they manage to find the right one.",
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<string> GetRecordRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (context.ToolName != ChangePublishedShiftTool.ToolName)
        {
            return null;
        }

        var (period, _, _) = await ShiftScheduleToolSupport.FindPeriodAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "scheduleId"), cancellationToken);
        var draft = period is null
            ? null
            : await ShiftScheduleToolSupport.FindDraftAsync(context.Services, period, WorkforceAdminTools.Read(context.Arguments, "shiftId"), cancellationToken);
        var published = draft is null
            ? null
            : await ShiftScheduleToolSupport.FindPublishedAsync(context.Services, draft, cancellationToken);

        // Without a published shift the tool changes nothing: it only says so.
        if (published is not { } shift)
        {
            return null;
        }

        if (await GetOwnRecordRefusalAsync(context, [shift.Data.WorkerId], cancellationToken) is { } ownShift)
        {
            return ownShift;
        }

        if (GivesShiftToWorker(context) && await GetOwnWorkerRefusalAsync(context, cancellationToken) is { } toThemselves)
        {
            return "A manager doesn't give a published shift to themselves. " + toThemselves;
        }

        return shift.Event.StartUtc <= context.Services.GetRequiredService<IClock>().UtcNow &&
            !await AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.ChangeStartedShifts)
            ? "Nothing was changed: this shift has started or ended, and the current user does not have the permission to change shifts that have started or ended."
            : null;
    }

    private static bool GivesShiftToWorker(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            SaveDraftShiftTool.ToolName => WorkforceAdminTools.ReadBool(context.Arguments, "open") != true && NamesWorker(context.Arguments),
            ChangePublishedShiftTool.ToolName => string.Equals(WorkforceAdminTools.Read(context.Arguments, "operation"), "Reassign", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }
}
