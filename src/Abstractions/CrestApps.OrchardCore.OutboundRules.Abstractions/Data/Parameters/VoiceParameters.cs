namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Voice"/>.
/// </summary>
public sealed class VoiceParameters
{
    /// <summary>
    /// Gets or sets a value indicating whether the voice says first that it is artificial.
    /// </summary>
    public bool DiscloseArtificialVoice { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the call says for whom it is made.
    /// </summary>
    public bool IdentifyCaller { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the call offers a way to stop further calls while it lasts.
    /// </summary>
    public bool OfferOptOut { get; set; }
}
