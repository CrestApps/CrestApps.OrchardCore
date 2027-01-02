using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// A group that time is totalled by, such as Payable, Billable, Break or Vacation. Each is a column of the time report.
/// </summary>
public sealed class TimeCategory : CatalogItem
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a short code for exports, such as PAY.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the color.
    /// </summary>
    public string Color { get; set; }

    /// <summary>
    /// Gets or sets where the column sits in the report; lower first.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets how a minute counts: 1 adds it as it is, 1.5 counts it half again (an overtime premium), 0.5 half.
    /// </summary>
    public decimal Factor { get; set; } = 1;

    /// <summary>
    /// Gets or sets whether it is in use.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
