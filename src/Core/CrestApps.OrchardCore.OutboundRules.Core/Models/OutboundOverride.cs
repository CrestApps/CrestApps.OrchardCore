using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A refusal a person set aside: one rule, for one number, for one attempt, with the reason they gave.
/// </summary>
public sealed class OutboundOverride
{
    /// <summary>
    /// Gets or sets the rule whose refusal was set aside.
    /// </summary>
    public string RuleId { get; set; }

    /// <summary>
    /// Gets or sets the number it is for.
    /// </summary>
    public PhoneNumber Destination { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who did.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who did, as it was then.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets when a permit was issued because of it.
    /// </summary>
    public DateTime? UsedUtc { get; set; }
}
