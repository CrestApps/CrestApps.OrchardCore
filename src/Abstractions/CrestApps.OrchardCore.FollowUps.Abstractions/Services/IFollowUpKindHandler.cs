using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Sends a step of one kind of follow-up: e-mails or notifies the recipient, or creates a task for the record's owner.
/// </summary>
/// <remarks>
/// The step runs in a unit of work of its own. When the handler returns, what it saved through the tenant's session is
/// committed and the step is recorded as sent, even when the follow-up was paused or canceled meanwhile; a recorded step
/// is never sent again. A handler that throws, returns <see cref="FollowUpStepResult.Retry"/>, or leaves something in
/// the session that can't be saved, is asked again later, so it sends last, after everything that can fail. A step can
/// still be sent twice when the site stops, or loses its database, after the handler sent and before the step is
/// recorded, and when a handler takes longer than five minutes, after which another node may take the step over. Where a
/// second message would do harm, give the receiving system a key made of the follow-up's id and the step's number.
/// <para>
/// Follow-ups doesn't know who asked not to be contacted, and neither does <see cref="IFollowUpNoticeSender"/>. A kind that
/// writes to people who may opt out, such as leads or contacts, has to ask <c>IContactOptOutResolver</c>
/// (<c>CrestApps.OrchardCore.Omnichannel.Core</c>) in its handler before each step, and return
/// <see cref="FollowUpStepResult.Stop"/> when they did. Whether a service message about an existing contract, such as a
/// renewal notice, goes out all the same is the kind's own decision.
/// </para>
/// </remarks>
public interface IFollowUpKindHandler
{
    /// <summary>
    /// Sends a step.
    /// </summary>
    /// <param name="context">The follow-up and the step.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What the handler did.</returns>
    Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default);
}
