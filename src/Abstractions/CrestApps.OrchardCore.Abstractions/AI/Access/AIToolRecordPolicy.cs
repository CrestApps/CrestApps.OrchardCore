using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// The base of a policy that loads the record a call is about and checks the permission on that record. The tool gets the
/// record that was checked from <see cref="AIToolAuthorizedRecordExtensions.GetAuthorizedRecord{TRecord}"/> and does not
/// load it again. One policy serves every tool that does the same thing to the same kind of record.
/// </summary>
/// <remarks>
/// The check runs once, before the tool. A tool that lists records still leaves out the ones its caller may not see.
/// </remarks>
/// <typeparam name="TRecord">The type of the record.</typeparam>
public abstract class AIToolRecordPolicy<TRecord> : AIToolPermissionPolicy
    where TRecord : class
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolRecordPolicy{TRecord}"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    protected AIToolRecordPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <summary>
    /// Loads the record, finds out whether the caller holds the permission on it, and hands it to the tool.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision. It is the same for a record that does not exist and one the caller may not use.</returns>
    public sealed override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var record = await FindAsync(context, cancellationToken);

        if (record is null)
        {
            return await CanRunWithoutRecordAsync(context)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse(GetRefusal(context));
        }

        return await IsAuthorizedAsync(context, record)
            ? AIToolAccessDecision.Allow(record)
            : AIToolAccessDecision.Refuse(GetRefusal(context));
    }

    /// <summary>
    /// Loads the record the arguments of the call name.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The record, or <see langword="null"/> when there is none.</returns>
    protected abstract ValueTask<TRecord> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether the caller may use the record. The default checks <see cref="AIToolPermissionPolicy.Permission"/>
    /// on it.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="record">The record.</param>
    /// <returns><see langword="true"/> when the caller may use it.</returns>
    protected virtual Task<bool> IsAuthorizedAsync(AIToolAccessContext context, TRecord record)
    {
        return AuthorizationService.AuthorizeAsync(context.User, Permission, record);
    }

    /// <summary>
    /// Determines whether the call may run when <see cref="FindAsync"/> finds no record. The default is no. Override it for
    /// a tool that also works without a record, such as one that lists the menus when the call names none, and check here
    /// what the caller needs for that: no permission was checked yet.
    /// </summary>
    /// <remarks>
    /// Answer yes only when the call names no record. A record that was named and not found stays a refusal, so the caller
    /// can't tell it from one they may not use.
    /// </remarks>
    /// <param name="context">The call.</param>
    /// <returns><see langword="true"/> when the call may run without a record.</returns>
    protected virtual Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return Task.FromResult(false);
    }

    /// <summary>
    /// Gets what the model is told when there is no such record or the caller may not use it. Name what was asked for and
    /// the tool that finds the right one, never which of the two it is.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns>The sentence, or <see langword="null"/> for the standard one.</returns>
    protected virtual string GetRefusal(AIToolAccessContext context)
    {
        return null;
    }
}
