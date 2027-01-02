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
    /// The feature id: the rules every outbound call and text is checked against, the stored decisions, and their
    /// screens.
    /// </summary>
    public const string FeatureId = "CrestApps.OrchardCore.OutboundRules";

    /// <summary>
    /// The route a phone sends the reason to when its user sets a refusal aside. It takes the form fields
    /// <c>decisionId</c> and <c>reason</c>.
    /// </summary>
    public const string OverrideRouteName = "OutboundRulesOverride";

    /// <summary>
    /// The country a number typed without its country code is read in.
    /// </summary>
    public const string DefaultCountry = "US";

    /// <summary>
    /// The group of the settings page.
    /// </summary>
    public const string SettingsGroupId = "outbound-rules";
}
