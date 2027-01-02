namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The stable codes of why a rule refused or deferred a contact. They are stored with the decision, counted in
/// telemetry and translated for people by the module's screens.
/// </summary>
public static class OutboundReasonCodes
{
    /// <summary>
    /// The rule has nothing against the contact.
    /// </summary>
    public const string Passed = "passed";

    /// <summary>
    /// The rule doesn't apply to this contact.
    /// </summary>
    public const string NotApplicable = "not-applicable";

    /// <summary>
    /// The check itself failed, so nothing was decided.
    /// </summary>
    public const string GateUnavailable = "gate-unavailable";

    /// <summary>
    /// A fact the rule needs could not be read.
    /// </summary>
    public const string EvidenceUnavailable = "evidence-unavailable";

    /// <summary>
    /// The path that asks isn't registered.
    /// </summary>
    public const string SourceNotRegistered = "source-not-registered";

    /// <summary>
    /// The path may not be used for this purpose, channel or technology.
    /// </summary>
    public const string SourceNotPermitted = "source-not-permitted";

    /// <summary>
    /// No rule is registered, so nothing can be allowed.
    /// </summary>
    public const string NoRules = "no-rules";

    /// <summary>
    /// The destination isn't a telephone number.
    /// </summary>
    public const string NoDestination = "no-destination";

    /// <summary>
    /// The destination is one the site never reaches.
    /// </summary>
    public const string DestinationNotAllowed = "destination-not-allowed";

    /// <summary>
    /// A call screener of another module refuses the call.
    /// </summary>
    public const string ScreenerRefused = "screener-refused";

    /// <summary>
    /// Where the person is isn't known.
    /// </summary>
    public const string PlaceUnknown = "place-unknown";

    /// <summary>
    /// The rules of the place have not been researched.
    /// </summary>
    public const string PlaceNotResearched = "place-not-researched";

    /// <summary>
    /// The country has no rule set.
    /// </summary>
    public const string CountryNotCovered = "country-not-covered";

    /// <summary>
    /// The rules of the place have not been reviewed, and nobody confirmed a review of their own.
    /// </summary>
    public const string RulesNotReviewed = "rules-not-reviewed";

    /// <summary>
    /// The review of a rule of the place ran out.
    /// </summary>
    public const string RuleExpired = "rule-expired";

    /// <summary>
    /// The person said stop.
    /// </summary>
    public const string OptedOut = "opted-out";

    /// <summary>
    /// The person said something that may be a stop, and somebody has to read it first.
    /// </summary>
    public const string PossibleStop = "possible-stop";

    /// <summary>
    /// The number is on a national do-not-call registry.
    /// </summary>
    public const string OnNationalRegistry = "on-national-registry";

    /// <summary>
    /// The number is on a do-not-call list the site keeps.
    /// </summary>
    public const string OnOwnList = "on-own-list";

    /// <summary>
    /// The copy of the registry is older than the rule allows.
    /// </summary>
    public const string RegistryCopyTooOld = "registry-copy-too-old";

    /// <summary>
    /// The registry can't answer for this number, such as an area code the site has no subscription for.
    /// </summary>
    public const string RegistryNotCovered = "registry-not-covered";

    /// <summary>
    /// The site has no way to ask the national registry.
    /// </summary>
    public const string RegistryNotSetUp = "registry-not-set-up";

    /// <summary>
    /// It is outside the hours the person may be contacted in.
    /// </summary>
    public const string OutsideHours = "outside-hours";

    /// <summary>
    /// The person may not be contacted on this day.
    /// </summary>
    public const string ClosedDay = "closed-day";

    /// <summary>
    /// It is outside the hours the site set for itself.
    /// </summary>
    public const string OutsideOwnHours = "outside-own-hours";

    /// <summary>
    /// No consent is on record.
    /// </summary>
    public const string ConsentMissing = "consent-missing";

    /// <summary>
    /// The consent on record is of a weaker kind than the rule needs.
    /// </summary>
    public const string ConsentTooWeak = "consent-too-weak";

    /// <summary>
    /// The consent on record was given to another seller.
    /// </summary>
    public const string ConsentForAnotherSeller = "consent-for-another-seller";

    /// <summary>
    /// The consent on record is for another channel.
    /// </summary>
    public const string ConsentForAnotherChannel = "consent-for-another-channel";

    /// <summary>
    /// The consent on record is for another purpose.
    /// </summary>
    public const string ConsentForAnotherPurpose = "consent-for-another-purpose";

    /// <summary>
    /// The consent on record doesn't cover this technology, such as an artificial voice.
    /// </summary>
    public const string ConsentLacksTechnology = "consent-lacks-technology";

    /// <summary>
    /// The consent on record ended.
    /// </summary>
    public const string ConsentEnded = "consent-ended";

    /// <summary>
    /// The consent on record was withdrawn.
    /// </summary>
    public const string ConsentRevoked = "consent-revoked";

    /// <summary>
    /// The person was contacted as often as the rule allows.
    /// </summary>
    public const string TooManyAttempts = "too-many-attempts";

    /// <summary>
    /// The campaign's answered calls reach nobody too often.
    /// </summary>
    public const string AbandonmentTooHigh = "abandonment-too-high";

    /// <summary>
    /// The activity used the attempts its campaign allows.
    /// </summary>
    public const string CampaignAttemptsUsed = "campaign-attempts-used";

    /// <summary>
    /// The campaign's pause after the last attempt isn't over.
    /// </summary>
    public const string CampaignPause = "campaign-pause";

    /// <summary>
    /// The number is known not to be in service.
    /// </summary>
    public const string NumberNotInService = "number-not-in-service";

    /// <summary>
    /// The number to show isn't one of the site's.
    /// </summary>
    public const string CallerIdNotOwned = "caller-id-not-owned";

    /// <summary>
    /// No number to show was given.
    /// </summary>
    public const string CallerIdMissing = "caller-id-missing";

    /// <summary>
    /// The sending number isn't registered for application texts.
    /// </summary>
    public const string SenderNotRegistered = "sender-not-registered";

    /// <summary>
    /// The number went to somebody else after the person agreed.
    /// </summary>
    public const string NumberReassigned = "number-reassigned";

    /// <summary>
    /// The callback was asked for too long ago.
    /// </summary>
    public const string CallbackTooOld = "callback-too-old";

    /// <summary>
    /// The callback was asked for from another number, or there is no record of the request.
    /// </summary>
    public const string CallbackNotRequested = "callback-not-requested";

    /// <summary>
    /// The attempt was made already.
    /// </summary>
    public const string AttemptAlreadyUsed = "attempt-already-used";

    /// <summary>
    /// The attempt isn't on record, so there is nothing to confirm.
    /// </summary>
    public const string AttemptNotFound = "attempt-not-found";
}
