using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Approvals.Core.Indexes;

/// <summary>
/// Finds approval delegations by delegator, delegate and days. The days are written <c>yyyy-MM-dd</c>, so they sort
/// and compare as text, with no time zone to shift them.
/// </summary>
public sealed class ApprovalDelegationIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the delegator's user id.
    /// </summary>
    public string DelegatorUserId { get; set; }

    /// <summary>
    /// Gets or sets the delegate's user id.
    /// </summary>
    public string DelegateUserId { get; set; }

    /// <summary>
    /// Gets or sets the first day, <c>yyyy-MM-dd</c>.
    /// </summary>
    public string StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day, <c>yyyy-MM-dd</c>.
    /// </summary>
    public string EndsOn { get; set; }

    /// <summary>
    /// Gets or sets when it was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Writes a day as the index keeps it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><c>yyyy-MM-dd</c>.</returns>
    public static string Day(DateOnly day)
        => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
