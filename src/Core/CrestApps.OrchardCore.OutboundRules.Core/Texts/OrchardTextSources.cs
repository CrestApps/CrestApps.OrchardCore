namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// Names the ways Orchard Core's own features text people.
/// </summary>
public static class OrchardTextSources
{
    /// <summary>
    /// A text through Orchard Core's SMS service that doesn't say what it is for, such as its workflow task.
    /// </summary>
    public const string Service = "orchard.sms";

    /// <summary>
    /// A sign-in code, or the code that confirms a phone number.
    /// </summary>
    public const string SignIn = "orchard.sms-sign-in";

    /// <summary>
    /// A notification to a user of the site who chose to get them by text.
    /// </summary>
    public const string Notification = "orchard.sms-notification";

    /// <summary>
    /// The test text of the SMS settings.
    /// </summary>
    public const string Test = "orchard.sms-test";
}
