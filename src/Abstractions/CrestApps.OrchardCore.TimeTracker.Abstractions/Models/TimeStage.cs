using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Something a person does while their time is tracked, such as Work, Break or Lunch.
/// </summary>
public sealed class TimeStage : CatalogItem
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a short code for exports and integrations, such as WORK.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the color.
    /// </summary>
    public string Color { get; set; }

    /// <summary>
    /// Gets or sets where it sits in lists and on the clock; lower first.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets the categories its time counts toward.
    /// </summary>
    public List<string> CategoryIds { get; set; } = [];

    /// <summary>
    /// Gets or sets whether people pick it themselves on their clock; others come only from integrations or managers.
    /// </summary>
    public bool SelfService { get; set; } = true;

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
