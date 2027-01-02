using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// The base of the policies of the workforce administration tools. A caller needs the permission of the matching admin page,
/// and everything the call names must belong to the teams they manage, as on those pages. Whoever manages the whole workforce
/// may name anything, or nothing.
/// </summary>
/// <remarks>
/// The tools ignore arguments they don't declare, so a policy looks only at the arguments its tool reads, by tool name.
/// </remarks>
internal abstract class ManagedTeamsPolicy : AIToolPermissionPolicy
{
    // The lists that show the records of the teams the caller manages when the call names no team, and whether they filter by
    // worker. They take the teams from the scope this rule hands them (WorkforceAdminTools.TeamFilterAsync).
    private static readonly Dictionary<string, bool> _lists = new(StringComparer.Ordinal)
    {
        [ListTimesheetsTool.ToolName] = true,
        [ListAttendanceExceptionsTool.ToolName] = true,
        [ListTimeOffRequestsTool.ToolName] = true,
        [ListShiftTradesTool.ToolName] = true,
        [ListPredictabilityPayTool.ToolName] = true,
        [ListShiftSchedulesTool.ToolName] = false,
        [ListOpenShiftsTool.ToolName] = false,
        [ListLaborRuleOverridesTool.ToolName] = false,
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="ManagedTeamsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    protected ManagedTeamsPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService)
    {
        ScopeService = scopeService;
    }

    /// <summary>
    /// Gets the service that knows which teams a user manages.
    /// </summary>
    protected IWorkforceScopeService ScopeService { get; }

    /// <inheritdoc/>
    public sealed override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await HasPermissionAsync(context))
        {
            return AIToolAccessDecision.Refuse();
        }

        var scope = await ScopeService.GetManagedScopeAsync(context.User, cancellationToken);

        if (!scope.All && WorkforceAdminTools.Read(context.Arguments, "teamName") is null && _lists.TryGetValue(context.ToolName, out var filtersByWorker))
        {
            return await ListsOwnTeamsAsync(context, scope, filtersByWorker, cancellationToken)
                ? AIToolAccessDecision.Allow(scope)
                : AIToolAccessDecision.Refuse(GetRefusal(context));
        }

        if (!scope.All && !await IsInScopeAsync(context, scope, cancellationToken))
        {
            return AIToolAccessDecision.Refuse(GetRefusal(context));
        }

        return await GetRecordRefusalAsync(context, cancellationToken) is { } refusal
            ? AIToolAccessDecision.Refuse(refusal)
            : AIToolAccessDecision.Allow();
    }

    /// <summary>
    /// Gets what the model is told when the record the call names, as it is now, needs a permission the caller doesn't hold,
    /// such as a shift that has started, or the caller's own record. It runs for a caller who manages the whole workforce
    /// too, and only once the record is known to be of a team the caller manages. The default refuses nothing.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, or <see langword="null"/> when nothing is refused.</returns>
    protected virtual ValueTask<string> GetRecordRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult<string>(null);
    }

    /// <summary>
    /// Determines whether the caller holds the permission the tool needs, whichever team the call is about. The default asks
    /// for <see cref="AIToolPermissionPolicy.Permission"/>.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns><see langword="true"/> when they hold it.</returns>
    protected virtual Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        return AuthorizationService.AuthorizeAsync(context.User, Permission);
    }

    /// <summary>
    /// Determines whether everything the call names belongs to the teams the caller manages. The answer is also no when the
    /// call names nothing, or something that does not exist.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="scope">The teams the caller manages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    protected abstract ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// Gets what the model is told when the call names nothing, something that does not exist, or something of another team.
    /// It never tells which of them it is.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns>The sentence.</returns>
    protected abstract string GetRefusal(AIToolAccessContext context);

    /// <summary>
    /// Determines whether the call names a team the caller manages, for a tool that works on a team and its sub-teams.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="scope">The teams the caller manages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    protected static async Task<bool> NamesOwnTeamAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var (teamIds, _) = await WorkforceAdminTools.TeamFilterAsync(context.Services, context.Arguments, cancellationToken);

        return teamIds is not null && teamIds.All(scope.Covers);
    }

    // A worker alone is enough here: the list leaves out their records of a team the caller doesn't manage.
    private async Task<bool> ListsOwnTeamsAsync(AIToolAccessContext context, WorkforceScope scope, bool filtersByWorker, CancellationToken cancellationToken)
    {
        if (scope.TeamIds.Count == 0)
        {
            return false;
        }

        return !NamesWorker(context.Arguments) || (filtersByWorker && await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken));
    }

    /// <summary>
    /// Determines whether the call names a team the caller manages, for a list that can be filtered by team and by worker. When
    /// it names both, both must be theirs. One that names no team is narrowed to the caller's teams instead.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="scope">The teams the caller manages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    protected async Task<bool> NamesOwnTeamAndWorkerAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return WorkforceAdminTools.Read(context.Arguments, "teamName") is not null &&
            await NamesOwnTeamAsync(context, scope, cancellationToken) &&
            (!NamesWorker(context.Arguments) || await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken));
    }

    /// <summary>
    /// Determines whether the arguments name a worker.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    protected static bool NamesWorker(AIFunctionArguments arguments)
    {
        return WorkforceAdminTools.Has(arguments, "workerId") || WorkforceAdminTools.Has(arguments, "workerName");
    }

    /// <summary>
    /// Determines whether the worker the arguments name is one the caller manages.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="arguments">The arguments that name the worker, as <c>workerId</c> or <c>workerName</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    protected async Task<bool> NamesOwnWorkerAsync(AIToolAccessContext context, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(context.Services, arguments, cancellationToken);

        return worker is not null && await ScopeService.ManagesWorkerAsync(context.User, worker, cancellationToken);
    }

    /// <summary>
    /// Determines whether every record the call names by ID belongs to a team the caller manages. One that does not refuses the
    /// whole call, so nothing is decided halfway.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="argumentName">The name of the argument that lists the IDs.</param>
    /// <param name="scope">The teams the caller manages.</param>
    /// <param name="getTeamIdAsync">Gets the team of a record, or <see langword="null"/> when there is no such record.</param>
    /// <returns><see langword="true"/> when they all do.</returns>
    protected static async Task<bool> NamesOwnRecordsAsync(
        AIToolAccessContext context,
        string argumentName,
        WorkforceScope scope,
        Func<string, Task<string>> getTeamIdAsync)
    {
        var ids = WorkforceAdminTools.ReadList(context.Arguments, argumentName);

        // The tool changes nothing when the call gives no ID, or more than it takes in one call: it only says so.
        if (ids.Count is 0 or > WorkforceAdminTools.MaxBulk)
        {
            return true;
        }

        foreach (var id in ids)
        {
            if (!scope.Covers(await getTeamIdAsync(id)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Refuses a decision on the caller's own record, as the admin pages do: a manager never decides their own on the
    /// strength of managing their own team.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="workerIds">The workers the record is about; an empty entry is skipped.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, or <see langword="null"/> when the caller may decide for all of them.</returns>
    protected async Task<string> GetOwnRecordRefusalAsync(AIToolAccessContext context, IEnumerable<string> workerIds, CancellationToken cancellationToken)
    {
        foreach (var workerId in workerIds.Where(workerId => !string.IsNullOrEmpty(workerId)).Distinct(StringComparer.Ordinal))
        {
            if (!await ScopeService.CanDecideForWorkerAsync(context.User, workerId, cancellationToken))
            {
                return WorkforceAdminTools.OwnRecord;
            }
        }

        return null;
    }

    /// <summary>
    /// Refuses a decision on the record of the worker the call names, when that is the caller.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, or <see langword="null"/> when it is somebody else, or nobody.</returns>
    protected async Task<string> GetOwnWorkerRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(context.Services, context.Arguments, cancellationToken);

        return await GetOwnRecordRefusalAsync(context, [worker?.ItemId], cancellationToken);
    }

    /// <summary>
    /// Refuses a decision on several records when the caller's own is among them, so nothing is decided halfway, and names
    /// the ones to leave out.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="argumentName">The name of the argument that lists the IDs.</param>
    /// <param name="getWorkerIdAsync">Gets the worker of a record, or <see langword="null"/> when there is no such record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, or <see langword="null"/> when none is the caller's own.</returns>
    protected async Task<string> GetOwnRecordsRefusalAsync(
        AIToolAccessContext context,
        string argumentName,
        Func<string, Task<string>> getWorkerIdAsync,
        CancellationToken cancellationToken)
    {
        var ids = WorkforceAdminTools.ReadList(context.Arguments, argumentName);

        if (ids.Count is 0 or > WorkforceAdminTools.MaxBulk)
        {
            return null;
        }

        var own = new List<string>();

        foreach (var id in ids)
        {
            if (await GetOwnRecordRefusalAsync(context, [await getWorkerIdAsync(id)], cancellationToken) is not null)
            {
                own.Add(id);
            }
        }

        if (own.Count == 0)
        {
            return null;
        }

        return own.Count == ids.Count
            ? WorkforceAdminTools.OwnRecord
            : $"Nothing was decided: some of these are the user's own records, which someone else has to decide. Leave these out and decide the others: {string.Join(", ", own)}.";
    }
}
