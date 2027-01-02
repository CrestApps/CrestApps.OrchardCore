using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// Starts when an approver's approvals are handed to a delegate.
/// </summary>
public sealed class ApprovalDelegationCreatedEvent : ApprovalDelegationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalDelegationCreatedEvent(IStringLocalizer<ApprovalDelegationCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(ApprovalDelegationCreatedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Approval Delegation Created"];
}
