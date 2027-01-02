namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// The contacts a rule is about. An empty list takes every value.
/// </summary>
public sealed class OutboundRuleScope
{
    /// <summary>
    /// Gets or sets the channels.
    /// </summary>
    public string[] Channels { get; set; } = [];

    /// <summary>
    /// Gets or sets the purposes.
    /// </summary>
    public string[] Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the purposes the rule isn't about, when it is about every other.
    /// </summary>
    public string[] ExceptPurposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the technologies, of which one is enough.
    /// </summary>
    public OutboundTechnology[] Technologies { get; set; } = [];

    /// <summary>
    /// Gets or sets who the law exempts and the platform can't tell, in words for the reviewer. The rule applies to
    /// them too, which is the safe side.
    /// </summary>
    public string[] ExemptionsNotApplied { get; set; } = [];

    /// <summary>
    /// Returns whether the rule is about a contact. When nobody said how the contact is made, every technology counts.
    /// </summary>
    /// <param name="channel">The contact's channel.</param>
    /// <param name="purpose">The contact's purpose.</param>
    /// <param name="technology">How the contact is made.</param>
    public bool Includes(string channel, string purpose, OutboundTechnology technology)
        => (Channels.Length == 0 || Channels.Contains(channel, StringComparer.OrdinalIgnoreCase)) &&
            (Purposes.Length == 0 || Purposes.Contains(purpose, StringComparer.OrdinalIgnoreCase)) &&
            !ExceptPurposes.Contains(purpose, StringComparer.OrdinalIgnoreCase) &&
            (Technologies.Length == 0 || technology == OutboundTechnology.None || Technologies.Any(item => (technology & item) != 0));
}
