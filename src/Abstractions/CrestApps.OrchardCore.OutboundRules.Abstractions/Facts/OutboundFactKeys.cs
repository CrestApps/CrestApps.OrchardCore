namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// The keys of the facts the platform's rules read, with the type of their value.
/// </summary>
public static class OutboundFactKeys
{
    /// <summary>
    /// The site's own stricter values and confirmations (<see cref="SiteRulesFact"/>).
    /// </summary>
    public const string SiteRules = "site-rules";

    /// <summary>
    /// The places the person can be in (<see cref="LocationFact"/>).
    /// </summary>
    public const string Location = "location";

    /// <summary>
    /// Whether the platform may reach the number at all (<see cref="DestinationFact"/>).
    /// </summary>
    public const string Destination = "destination";

    /// <summary>
    /// Whether the person said stop (<see cref="OptOutFact"/>).
    /// </summary>
    public const string OptOut = "opt-out";

    /// <summary>
    /// The do-not-call lists and what each says (<see cref="DoNotCallFact"/>).
    /// </summary>
    public const string DoNotCall = "do-not-call";

    /// <summary>
    /// The consents on record (<see cref="ConsentGrantsFact"/>).
    /// </summary>
    public const string ConsentGrants = "consent-grants";

    /// <summary>
    /// The attempts made already (<see cref="AttemptsFact"/>).
    /// </summary>
    public const string Attempts = "attempts";

    /// <summary>
    /// The campaign's answered and abandoned calls (<see cref="AbandonmentFact"/>).
    /// </summary>
    public const string Abandonment = "abandonment";

    /// <summary>
    /// The campaign's own limits and how much of them is used (<see cref="CampaignAttemptsFact"/>).
    /// </summary>
    public const string CampaignAttempts = "campaign-attempts";

    /// <summary>
    /// Whose the number to show is (<see cref="CallerIdFact"/>).
    /// </summary>
    public const string CallerId = "caller-id";

    /// <summary>
    /// How the sending number is registered (<see cref="SenderRegistrationFact"/>).
    /// </summary>
    public const string SenderRegistration = "sender-registration";

    /// <summary>
    /// Whether the number went to somebody else (<see cref="ReassignedNumberFact"/>).
    /// </summary>
    public const string ReassignedNumber = "reassigned-number";

    /// <summary>
    /// The business hours schedules to keep besides the law's (<see cref="OwnHoursFact"/>).
    /// </summary>
    public const string OwnHours = "own-hours";
}
