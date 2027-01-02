namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Questions about an <see cref="OutboundTechnology"/>.
/// </summary>
public static class OutboundTechnologyExtensions
{
    private const OutboundTechnology Automated =
        OutboundTechnology.AutomatedDialing |
        OutboundTechnology.ArtificialVoice |
        OutboundTechnology.PrerecordedVoice |
        OutboundTechnology.AIConversation |
        OutboundTechnology.BulkMessage;

    /// <summary>
    /// Returns whether the contact is automated: the platform starts it, or something other than a person speaks. An
    /// unknown technology is automated, because the stricter rules are the safe reading.
    /// </summary>
    /// <param name="technology">The technology.</param>
    public static bool IsAutomated(this OutboundTechnology technology)
        => technology == OutboundTechnology.None || (technology & Automated) != 0;

    /// <summary>
    /// Returns whether something other than a live person speaks.
    /// </summary>
    /// <param name="technology">The technology.</param>
    public static bool HasArtificialVoice(this OutboundTechnology technology)
        => (technology & (OutboundTechnology.ArtificialVoice | OutboundTechnology.PrerecordedVoice)) != 0;
}
