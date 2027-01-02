namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// A warranty.
/// </summary>
public sealed class AssetWarranty
{
    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Gets or sets who gives it.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets its terms.
    /// </summary>
    public string Terms { get; set; }

    /// <summary>
    /// Tells whether the warranty covers a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Covers(DateOnly date) => (StartDate is null || StartDate <= date) && EndDate is not null && date <= EndDate;
}
