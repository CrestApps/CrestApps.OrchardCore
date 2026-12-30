using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.ContactCenter.Models;
using CrestApps.OrchardCore.Workforce.ContactCenter.Services;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.AI.Access;

/// <summary>
/// Checks who may see and correct the adherence of the agents in the teams they manage, as the Adherence pages do: seeing it
/// needs the permission to view adherence, and recording or deleting an exception the one to manage it. Whoever manages the
/// whole workforce may name anyone, or nobody.
/// </summary>
/// <remarks>
/// The tools ignore arguments they don't declare, so the policy looks only at the arguments each tool reads, by tool name.
/// </remarks>
internal sealed class TeamAdherencePolicy : AIToolPermissionPolicy
{
    private readonly IWorkforceScopeService _scopeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamAdherencePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamAdherencePolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService)
    {
        _scopeService = scopeService;
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ViewAdherence;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var permission = context.ToolName is AddAdherenceExceptionTool.ToolName or DeleteAdherenceExceptionTool.ToolName
            ? WorkforcePermissions.ManageAdherence
            : Permission;

        if (!await AuthorizationService.AuthorizeAsync(context.User, permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var scope = await _scopeService.GetManagedScopeAsync(context.User, cancellationToken);

        if (!scope.All && !await IsInScopeAsync(context, scope, cancellationToken))
        {
            return AIToolAccessDecision.Refuse(GetRefusal(context));
        }

        return await GetOwnAdherenceRefusalAsync(context, cancellationToken) is { } refusal
            ? AIToolAccessDecision.Refuse(refusal)
            : AIToolAccessDecision.Allow();
    }

    // As the page: a manager doesn't excuse their own adherence on the strength of managing their own team. Without a worker
    // or an exception the tool changes nothing: it only says so.
    private async Task<string> GetOwnAdherenceRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (context.ToolName == AddAdherenceExceptionTool.ToolName)
        {
            var (worker, _) = await ContactCenterWorkforceTools.FindWorkerAsync(context.Services, context.Arguments, cancellationToken);

            return worker is null || await _scopeService.CanDecideForWorkerAsync(context.User, worker.ItemId, cancellationToken)
                ? null
                : "Nothing was recorded: the user can't record an exception on their own adherence. Someone else has to.";
        }

        if (context.ToolName == DeleteAdherenceExceptionTool.ToolName)
        {
            var exception = await FindExceptionAsync(context, cancellationToken);

            return exception is null || await _scopeService.CanDecideForWorkerAsync(context.User, exception.WorkerId, cancellationToken)
                ? null
                : "Nothing was deleted: the user can't change the exceptions on their own adherence. Someone else has to.";
        }

        return null;
    }

    private static async Task<AdherenceException> FindExceptionAsync(AIToolAccessContext context, CancellationToken cancellationToken)
        => ContactCenterWorkforceTools.Read(context.Arguments, "exceptionId") is { } exceptionId
            ? await context.Services.GetRequiredService<AdherenceService>().FindExceptionAsync(exceptionId, cancellationToken)
            : null;

    private async Task<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            OutOfAdherenceTool.ToolName => await NamesOwnTeamByNameAsync(context, scope, cancellationToken),

            // With a worker named, the list is that worker's and the team is not looked at.
            ListAdherenceExceptionsTool.ToolName when !NamesWorker(context) => await NamesOwnTeamAsync(context, scope, cancellationToken),
            ListAdherenceExceptionsTool.ToolName or GetAdherenceDayTool.ToolName or AddAdherenceExceptionTool.ToolName => await NamesOwnWorkerAsync(context, cancellationToken),
            DeleteAdherenceExceptionTool.ToolName => await NamesOwnExceptionAsync(context, cancellationToken),
            _ => false,
        };
    }

    private static string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            OutOfAdherenceTool.ToolName => "The current user sees the adherence of the teams they manage. Name one of those teams (teamName).",
            ListAdherenceExceptionsTool.ToolName => "The current user sees the adherence exceptions of the teams they manage. Name one of those teams (teamName), or one worker in them (workerId or workerName).",
            DeleteAdherenceExceptionTool.ToolName => "Nothing was deleted: the current user manages nobody with such an adherence exception. Use listAdherenceExceptions with a team they manage to find the right one.",
            _ => "The current user manages no such worker. Name one worker of a team they manage by workerId, or by a workerName only one person has.",
        };
    }

    private static bool NamesWorker(AIToolAccessContext context)
    {
        return ContactCenterWorkforceTools.Has(context.Arguments, "workerId") || ContactCenterWorkforceTools.Has(context.Arguments, "workerName");
    }

    // The tool finds a team by its name only. When teams share a name, every one of them must be the caller's.
    private static async Task<bool> NamesOwnTeamByNameAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        if (WorkforceNames.Normalize(ContactCenterWorkforceTools.Read(context.Arguments, "teamName")) is not { } teamName)
        {
            return false;
        }

        var teams = (await context.Services.GetRequiredService<ITeamManager>().GetAllAsync(cancellationToken))
            .Where(team => WorkforceNames.Normalize(team.Name) == teamName)
            .ToList();

        return teams.Count > 0 && teams.All(team => scope.Covers(team.ItemId));
    }

    private static async Task<bool> NamesOwnTeamAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var (teamIds, _) = await ContactCenterWorkforceTools.TeamFilterAsync(context.Services, context.Arguments, cancellationToken);

        return teamIds is not null && teamIds.All(scope.Covers);
    }

    private async Task<bool> NamesOwnWorkerAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (worker, _) = await ContactCenterWorkforceTools.FindWorkerAsync(context.Services, context.Arguments, cancellationToken);

        return worker is not null && await _scopeService.ManagesWorkerAsync(context.User, worker, cancellationToken);
    }

    private async Task<bool> NamesOwnExceptionAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (await FindExceptionAsync(context, cancellationToken) is not { } exception)
        {
            return false;
        }

        // As on the Adherence Exceptions page, the exception of a worker who no longer exists can be cleaned up.
        return await context.Services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(exception.WorkerId, cancellationToken) is not { } worker ||
            await _scopeService.ManagesWorkerAsync(context.User, worker, cancellationToken);
    }
}
