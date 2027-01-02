using CrestApps.OrchardCore.ContactCenter.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContactCenter.Core.Indexes;

/// <summary>
/// Files every dialer call a person answered, and every one that was abandoned, under its campaign and day, so the
/// share of abandoned calls is counted per campaign without reading the events.
/// </summary>
public sealed class DialerCampaignAnswerIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the id of the <see cref="InteractionEvent"/> document.
    /// </summary>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the campaign the call belongs to.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the day it happened, in coordinated universal time.
    /// </summary>
    public DateTime DayUtc { get; set; }

    /// <summary>
    /// Gets or sets 1 when a person answered, otherwise 0.
    /// </summary>
    public int Answered { get; set; }

    /// <summary>
    /// Gets or sets 1 when the call was abandoned, otherwise 0.
    /// </summary>
    public int Abandoned { get; set; }
}
