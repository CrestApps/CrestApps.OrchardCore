namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Names shared by the Outbound Rules building block and the modules that ask it.
/// </summary>
public static class OutboundRulesConstants
{
    /// <summary>
    /// The document collection of the stored decisions.
    /// </summary>
    public const string CollectionName = "OutboundRules";

    /// <summary>
    /// The purpose under which an erased number is hashed with the site's key.
    /// </summary>
    public const string DestinationHashPurpose = "OutboundRules.Destination";

    /// <summary>
    /// The feature ids of the Outbound Rules module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The rules every outbound call and text is checked against, the stored decisions, and their screens.
        /// </summary>
        public const string OutboundRules = "CrestApps.OrchardCore.OutboundRules";
    }
}
