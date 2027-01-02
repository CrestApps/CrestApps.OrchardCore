namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// A higher limit an operator granted a child tenant for some time, such as more learners in the month of a campaign.
/// </summary>
public sealed class ChildTenantLimitException
{
    /// <summary>
    /// Gets or sets the kind of the limit it replaces.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the limit that applies while the exception does.
    /// </summary>
    public long Limit { get; set; }

    /// <summary>
    /// Gets or sets the last day the exception applies, in the time zone of the child tenant.
    /// </summary>
    public DateOnly EndsOn { get; set; }

    /// <summary>
    /// Gets or sets why it was granted.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the name of the person who granted it.
    /// </summary>
    public string GrantedBy { get; set; }
}
