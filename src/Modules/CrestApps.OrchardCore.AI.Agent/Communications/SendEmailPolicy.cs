using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// Decides who may call <c>sendEmail</c> with <see cref="SendEmailRecipientRule"/>, before anyone is asked to approve the
/// e-mail: a person is never asked to allow a message that would then be refused. The tool applies the same rule again,
/// because the rule also gives it the only address it may use.
/// </summary>
/// <remarks>
/// The tool is offered to callers with the permission only: an offer is remembered for the request, so it can't depend on
/// the conversation. No channel opens an e-mail conversation yet; the one that does must also offer the tool there.
/// </remarks>
internal sealed class SendEmailPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SendEmailPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SendEmailPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => SendEmailRecipientRule.Instance.Permission;

    /// <summary>
    /// Gets a value indicating whether the policy also decides for a caller who is not signed in: the customer of an e-mail
    /// conversation is not.
    /// </summary>
    public override bool DecidesForVisitors => true;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var decision = await SendEmailRecipientRule.Instance.DecideAsync(context.Services, context.User, context.Arguments);

        return decision.IsAllowed
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(ConversationRecipientRule.Refusal);
    }
}
