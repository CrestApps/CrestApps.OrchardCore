namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The families of outbound rules. The list is open: a module that adds a rule of its own may use its own family.
/// </summary>
public static class OutboundRuleFamilies
{
    /// <summary>
    /// Whether the request can be judged at all: a registered source, a usable number, rules for the place, and a
    /// review of those rules.
    /// </summary>
    public const string Coverage = "coverage";

    /// <summary>
    /// Destinations the site never reaches, such as emergency and premium numbers.
    /// </summary>
    public const string Destination = "destination";

    /// <summary>
    /// What the person said: stop, or start again.
    /// </summary>
    public const string OptOut = "opt-out";

    /// <summary>
    /// National do-not-call registries and the lists a site keeps itself.
    /// </summary>
    public const string Registry = "registry";

    /// <summary>
    /// The hours, days and holidays a person may be contacted in, at their own place.
    /// </summary>
    public const string Hours = "hours";

    /// <summary>
    /// The consent a purpose and a technology need.
    /// </summary>
    public const string Consent = "consent";

    /// <summary>
    /// How far a stop reaches, and how soon it is honored.
    /// </summary>
    public const string Revocation = "revocation";

    /// <summary>
    /// How often a person may be contacted.
    /// </summary>
    public const string Frequency = "frequency";

    /// <summary>
    /// The share of answered calls that may reach nobody, and the message they hear.
    /// </summary>
    public const string Abandonment = "abandonment";

    /// <summary>
    /// The limits of a campaign: its attempts, its pause between them, and numbers known to be dead.
    /// </summary>
    public const string Campaign = "campaign";

    /// <summary>
    /// What an artificial or AI voice has to say about itself.
    /// </summary>
    public const string Voice = "voice";

    /// <summary>
    /// What a recorded call has to say or ask.
    /// </summary>
    public const string Recording = "recording";

    /// <summary>
    /// What a text has to contain: who sends it and how to stop it.
    /// </summary>
    public const string MessageContent = "message-content";

    /// <summary>
    /// The number shown to the person.
    /// </summary>
    public const string CallerId = "caller-id";

    /// <summary>
    /// The registration of the sender of application texts.
    /// </summary>
    public const string Registration = "registration";

    /// <summary>
    /// Whether the number went to somebody else since the person agreed.
    /// </summary>
    public const string ReassignedNumber = "reassigned-number";

    /// <summary>
    /// A callback the person asked for: when they asked, from which number, and until when it counts.
    /// </summary>
    public const string RequestedCallback = "requested-callback";
}
