namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Registration"/>.
/// </summary>
public sealed class RegistrationParameters
{
    /// <summary>
    /// Gets or sets how many hours the carrier's last answer counts while it can't be asked.
    /// </summary>
    public int LastKnownHours { get; set; }
}
