using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// The names people read for a change's type, state, risk and approval, instead of the enum values
/// ("AwaitingApproval", "BackedOut"...). Views inject <c>IStringLocalizer&lt;ChangeNames&gt;</c> to use them.
/// </summary>
public sealed class ChangeNames
{
    private ChangeNames()
    {
    }

    /// <summary>
    /// Returns the name of a change type.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="type">The type.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, ChangeType type)
        => type switch
        {
            ChangeType.Standard => S["Standard"],
            ChangeType.Normal => S["Normal"],
            ChangeType.Emergency => S["Emergency"],
            _ => type.ToString(),
        };

    /// <summary>
    /// Returns the name of a change state.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="state">The state.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, ChangeState state)
        => state switch
        {
            ChangeState.Draft => S["Draft"],
            ChangeState.Assessment => S["Assessment"],
            ChangeState.AwaitingApproval => S["Awaiting approval"],
            ChangeState.Approved => S["Approved"],
            ChangeState.Rejected => S["Rejected"],
            ChangeState.Scheduled => S["Scheduled"],
            ChangeState.Implementing => S["Implementing"],
            ChangeState.Implemented => S["Implemented"],
            ChangeState.BackedOut => S["Backed out"],
            ChangeState.Review => S["Review"],
            ChangeState.Closed => S["Closed"],
            _ => state.ToString(),
        };

    /// <summary>
    /// Returns the name of a change risk.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="risk">The risk.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, ChangeRisk risk)
        => risk switch
        {
            ChangeRisk.Low => S["Low"],
            ChangeRisk.Medium => S["Medium"],
            ChangeRisk.High => S["High"],
            ChangeRisk.Critical => S["Critical"],
            _ => risk.ToString(),
        };

    /// <summary>
    /// Returns the name of a change's approval outcome.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="outcome">The outcome.</param>
    /// <returns>Its name.</returns>
    public static string Of(IStringLocalizer S, ChangeApprovalOutcome outcome)
        => outcome switch
        {
            ChangeApprovalOutcome.None => S["None"],
            ChangeApprovalOutcome.Pending => S["Pending"],
            ChangeApprovalOutcome.Approved => S["Approved"],
            ChangeApprovalOutcome.Rejected => S["Rejected"],
            _ => outcome.ToString(),
        };
}
