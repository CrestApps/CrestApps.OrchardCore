namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Frequency"/>.
/// </summary>
public sealed class FrequencyParameters
{
    /// <summary>
    /// Gets or sets how many contacts are allowed in the time.
    /// </summary>
    public int MaximumAttempts { get; set; }

    /// <summary>
    /// Gets or sets the time, in hours.
    /// </summary>
    public int WindowHours { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only contacts about the same subject count together.
    /// </summary>
    public bool SameTopicOnly { get; set; }

    /// <summary>
    /// Gets or sets the channels that count together; empty for the contact's own.
    /// </summary>
    public string[] CountedChannels { get; set; } = [];
}
