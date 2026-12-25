using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Approvals.Models;

/// <summary>
/// A person's approvals handed to another for a while, such as during a vacation: from the first to the last day, the
/// delegate may decide what the delegator may, and each decision records that it was made on the delegator's behalf.
/// The delegator may still decide too.
/// </summary>
public sealed class ApprovalDelegation : CatalogItem
{
    /// <summary>
    /// Gets or sets the user id of the person whose approvals are handed over.
    /// </summary>
    public string DelegatorUserId { get; set; }

    /// <summary>
    /// Gets or sets their user name, as shown.
    /// </summary>
    public string DelegatorName { get; set; }

    /// <summary>
    /// Gets or sets the user id of the person who decides in their place.
    /// </summary>
    public string DelegateUserId { get; set; }

    /// <summary>
    /// Gets or sets their user name, as shown.
    /// </summary>
    public string DelegateName { get; set; }

    /// <summary>
    /// Gets or sets the first day, in the site's time zone.
    /// </summary>
    public DateOnly StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day, in the site's time zone; the delegation holds through it.
    /// </summary>
    public DateOnly EndsOn { get; set; }

    /// <summary>
    /// Gets or sets the approval types handed over (a request's <c>SubjectKind</c>); empty for every type.
    /// </summary>
    public List<string> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets why, as people see it.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets when it was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets who made it.
    /// </summary>
    public string CreatedById { get; set; }

    /// <summary>
    /// Returns whether the delegation holds on a day for an approval type.
    /// </summary>
    /// <param name="day">The day, in the site's time zone.</param>
    /// <param name="type">The approval type, or <see langword="null"/> for any.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Covers(DateOnly day, string type)
        => day >= StartsOn
            && day <= EndsOn
            && (Types is not { Count: > 0 } || string.IsNullOrEmpty(type) || Types.Contains(type, StringComparer.OrdinalIgnoreCase));
}
