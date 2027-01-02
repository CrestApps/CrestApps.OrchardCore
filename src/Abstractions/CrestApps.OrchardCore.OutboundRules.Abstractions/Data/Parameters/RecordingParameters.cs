namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Recording"/>.
/// </summary>
public sealed class RecordingParameters
{
    /// <summary>
    /// Gets or sets a value indicating whether everybody in the call has to agree, not only one of them.
    /// </summary>
    public bool ConsentOfAll { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the call has to say that it is recorded.
    /// </summary>
    public bool Disclose { get; set; }
}
