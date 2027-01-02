using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// Starts when a delegation is removed.
/// </summary>
public sealed class ApprovalDelegationRemovedEvent : ApprovalDelegationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationRemovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalDelegationRemovedEvent(IStringLocalizer<ApprovalDelegationRemovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(ApprovalDelegationRemovedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Approval Delegation Removed"];
}
