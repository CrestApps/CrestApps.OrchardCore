namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// How a consent was given.
/// </summary>
public static class ConsentGrantMethods
{
    /// <summary>
    /// A form on a web page or in an app.
    /// </summary>
    public const string WebForm = "WebForm";

    /// <summary>
    /// A paper form.
    /// </summary>
    public const string Paper = "Paper";

    /// <summary>
    /// A signed contract or signature request.
    /// </summary>
    public const string Signature = "Signature";

    /// <summary>
    /// Said on a call.
    /// </summary>
    public const string PhoneCall = "PhoneCall";

    /// <summary>
    /// A text or an e-mail from the person.
    /// </summary>
    public const string Message = "Message";

    /// <summary>
    /// Said in person.
    /// </summary>
    public const string InPerson = "InPerson";

    /// <summary>
    /// Nobody said it: it follows from what the person did.
    /// </summary>
    public const string Implied = "Implied";

    /// <summary>
    /// Gets every way.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [WebForm, Paper, Signature, PhoneCall, Message, InPerson, Implied];
}
