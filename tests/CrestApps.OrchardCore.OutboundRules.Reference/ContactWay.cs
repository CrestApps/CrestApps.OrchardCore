namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// How a contact is made, in the words of the laws rather than of a dialer.
/// </summary>
[Flags]
public enum ContactWay
{
    /// <summary>Nobody said. Everything that may be stricter counts.</summary>
    Unknown = 0,

    /// <summary>A person chooses the number and talks.</summary>
    ByHand = 1,

    /// <summary>A system chooses the number from a list.</summary>
    FromAList = 2,

    /// <summary>A voice that isn't a live person's.</summary>
    WithAMadeVoice = 4,
}
