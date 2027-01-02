using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may see the labor rule overrides and work with the predictability pay of the teams they manage, as the Rule
/// Overrides and Predictability Pay pages do. Each of the two has its own permission.
/// </summary>
internal sealed class TeamLaborRulesPolicy : ManagedTeamsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TeamLaborRulesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamLaborRulesPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService, scopeService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ApprovePredictabilityPay;

    /// <summary>
    /// Determines whether a user may pick the tools. The permission for labor rules or for predictability pay is enough; the
    /// call asks for the one it needs.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ApprovePredictabilityPay) ||
            await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ManageLaborRules);
    }

    /// <inheritdoc/>
    protected override Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        return context.ToolName == ListLaborRuleOverridesTool.ToolName
            ? AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.ManageLaborRules)
            : base.HasPermissionAsync(context);
    }

    /// <inheritdoc/>
    protected override async ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            ListLaborRuleOverridesTool.ToolName => await NamesOwnTeamAsync(context, scope, cancellationToken),
            ListPredictabilityPayTool.ToolName => await NamesOwnTeamAndWorkerAsync(context, scope, cancellationToken),
            DecidePredictabilityPayTool.ToolName => await NamesOwnRecordsAsync(context, "entryIds", scope,
                async id => (await context.Services.GetRequiredService<IPredictabilityPayService>().FindAsync(id, cancellationToken))?.TeamId),
            _ => false,
        };
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            ListLaborRuleOverridesTool.ToolName => "The current user sees the labor rule overrides of the teams they manage. Leave teamName out for all of those teams, or name one of them.",
            ListPredictabilityPayTool.ToolName => "The current user sees the predictability pay of the teams they manage. Leave teamName out for all of those teams, or name one of them, and name only workers of those teams (workerId, or a workerName only one person has).",
            _ => "Nothing was decided: the current user does not manage the team of every predictability pay entry with these IDs. Use listPredictabilityPay with a team they manage to find the right ones.",
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<string> GetRecordRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            DecidePredictabilityPayTool.ToolName => await GetOwnRecordsRefusalAsync(context, "entryIds",
                async id => (await context.Services.GetRequiredService<IPredictabilityPayService>().FindAsync(id, cancellationToken))?.WorkerId, cancellationToken),
            _ => null,
        };
    }
}
