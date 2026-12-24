using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Core.Models;

/// <summary>
/// Represents a reusable outbound dialing configuration: a dialing mode, provider, and compliance settings
/// that can be applied to any campaign. A profile is not tied to a campaign or queue; the campaign is chosen
/// when inventory is loaded (on the activity batch), and each loaded activity carries the profile that dials it.
/// </summary>
public sealed class DialerProfile : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the unique name of the dialer profile.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the description of the dialer profile.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the dialing mode that controls pacing and agent reservation behavior.
    /// </summary>
    public DialerMode Mode { get; set; } = DialerMode.Preview;

    /// <summary>
    /// Gets or sets the technical name of the Contact Center voice provider that places calls, or null for the default.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the number of calls placed per available agent for power dialing.
    /// </summary>
    public int CallsPerAgent { get; set; } = 1;

    /// <summary>
    /// Gets or sets the maximum number of dialing attempts allowed per activity.
    /// </summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>
    /// Gets or sets the delay, in minutes, before a no-answer activity is retried.
    /// </summary>
    public int RetryDelayMinutes { get; set; } = 60;

    /// <summary>
    /// Gets or sets whether automated dialing asks the provider to tell a person from an answering machine before
    /// the agent is connected. A call a machine answers is hung up and tried again later, so agents only hear people.
    /// Preview dialing ignores it: the agent placed the call and is already listening.
    /// </summary>
    public DialerAnsweringMachineDetection AnsweringMachineDetection { get; set; }

    /// <summary>
    /// Gets or sets the most seconds the provider may take to tell a person from an answering machine. The person who
    /// answers hears silence until it decides, so the agent is connected when the time is up even if it is still unsure.
    /// Zero means <see cref="DialerAbandonment.DefaultAnsweringMachineDetectionSeconds"/>.
    /// </summary>
    public int AnsweringMachineDetectionSeconds { get; set; } = DialerAbandonment.DefaultAnsweringMachineDetectionSeconds;

    /// <summary>
    /// Gets or sets how many seconds an automated call rings before it is given up as unanswered. Automated dialing
    /// never rings for less than <see cref="DialerAbandonment.MinimumRingTimeoutSeconds"/>, whatever is stored here,
    /// because the common abandoned-call rules expect an unanswered call to ring for at least fifteen seconds.
    /// </summary>
    public int RingTimeoutSeconds { get; set; } = DialerAbandonment.DefaultRingTimeoutSeconds;

    /// <summary>
    /// The shortest time a preview offer may stay with the agent it was offered to, in seconds.
    /// </summary>
    public const int MinimumPreviewOfferTimeoutSeconds = 15;

    /// <summary>
    /// The longest time a preview offer may stay with the agent it was offered to, in seconds.
    /// </summary>
    public const int MaximumPreviewOfferTimeoutSeconds = 3600;

    /// <summary>
    /// The time a preview offer stays with the agent when the profile does not say, in seconds.
    /// </summary>
    public const int DefaultPreviewOfferTimeoutSeconds = 180;

    /// <summary>
    /// Gets or sets how many seconds a preview record stays reserved for the agent it was offered to before it goes
    /// back to the queue for someone else.
    /// </summary>
    /// <remarks>
    /// A campaign's queue is never stored, so it has no offer timeout of its own, and a preview offer used to expire
    /// after thirty seconds. Reviewing a record, updating the contact and choosing a disposition takes longer than
    /// that, so the offer expired under the agent, the record was offered again, and the agent was refused the
    /// disposition they had just filled in. Zero means <see cref="DefaultPreviewOfferTimeoutSeconds"/>.
    /// </remarks>
    public int PreviewOfferTimeoutSeconds { get; set; } = DefaultPreviewOfferTimeoutSeconds;

    /// <summary>
    /// Gets or sets the seconds added to a preview offer when the agent asks for more time.
    /// </summary>
    /// <remarks>
    /// Reviewing a record before dialing sometimes takes longer than the offer allows, and losing the offer
    /// means the review work is thrown away and the record goes back to the queue. Asking for more time keeps
    /// the record with the agent who has already started on it.
    /// </remarks>
    public int PreviewExtensionSeconds { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many times one preview offer may be extended.
    /// </summary>
    /// <remarks>
    /// A cap is what keeps "more time" from becoming "indefinitely", which would let one agent hold a record
    /// out of the queue for as long as they liked.
    /// </remarks>
    public int MaxPreviewExtensions { get; set; } = 2;

    /// <summary>
    /// Gets or sets the caller identifier presented to the customer when supported.
    /// </summary>
    public string CallerId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="CallerId"/> is presented even for an agent who has their own
    /// outbound line. When <see langword="false"/>, an agent with a line calls from it and <see cref="CallerId"/>
    /// applies to everybody else.
    /// </summary>
    public bool AlwaysUseCallerId { get; set; }

    /// <summary>
    /// Gets or sets the ISO 3166-1 alpha-2 region a destination is read in when it carries no country
    /// calling code. A campaign's activities are commonly imported in national format, and without a region
    /// such a destination cannot be canonicalized, so it cannot be compared with a do-not-call registry or
    /// matched to a regional calling calendar and the attempt is suppressed instead.
    /// </summary>
    public string DefaultRegionCode { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether do-not-call and communication preferences suppress activities.
    /// </summary>
    public bool RespectDoNotCall { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether calls are restricted by business-hours calendars.
    /// </summary>
    public bool EnforceCallingWindow { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether outbound dialing is gated by a rolling abandonment-rate cap.
    /// The cap only constrains automated pacing modes, because manual and preview dialing bind an agent to
    /// every call and cannot abandon a connected party.
    /// </summary>
    public bool EnforceAbandonmentCap { get; set; }

    /// <summary>
    /// Gets or sets the maximum tolerated rolling abandonment rate, expressed as a percentage of calls a
    /// live person answered. A value of 3 keeps abandonment at or below three percent.
    /// </summary>
    public double MaxAbandonmentRatePercent { get; set; } = 3;

    /// <summary>
    /// Gets or sets the minimum number of live-answered calls that must accumulate in the rolling window
    /// before the abandonment rate is enforced, avoiding volatile suppression on small samples.
    /// </summary>
    public int AbandonmentSampleFloor { get; set; } = 30;

    /// <summary>
    /// Gets or sets a value indicating whether an abandoned automated call plays the abandoned-call message
    /// that identifies the caller instead of being dropped silently.
    /// </summary>
    public bool SafeHarborEnabled { get; set; }

    /// <summary>
    /// Gets or sets the abandoned-call message spoken to a person who answered when no agent can be connected.
    /// <see cref="DialerAbandonment.CompanyToken"/> and <see cref="DialerAbandonment.NumberToken"/> are replaced
    /// with the site name and the number the call was placed from.
    /// </summary>
    public string SafeHarborMessage { get; set; }

    /// <summary>
    /// Gets or sets how a Predictive profile paces its calls. Ignored by every other mode.
    /// </summary>
    public PredictivePacingModel PredictivePacingModel { get; set; } = PredictivePacingModel.ReservedPerCall;

    /// <summary>
    /// Gets or sets the abandonment rate, as a percentage of calls a person answered, that over-dialing steers toward.
    /// It must stay below <see cref="MaxAbandonmentRatePercent"/>, which is the hard limit: the target leaves room for
    /// the difference between what was predicted and what happened.
    /// </summary>
    public double TargetAbandonmentRatePercent { get; set; } = PredictiveDialingDefaults.TargetAbandonmentRatePercent;

    /// <summary>
    /// Gets or sets the most calls over-dialing may have ringing for each available agent, between
    /// <see cref="PredictiveDialingDefaults.MinLinesPerAgent"/> and <see cref="PredictiveDialingDefaults.MaxLinesPerAgent"/>,
    /// whatever the measured answer rate suggests.
    /// </summary>
    public double MaxLinesPerAgent { get; set; } = PredictiveDialingDefaults.LinesPerAgent;

    /// <summary>
    /// Gets or sets the most calls a Predictive profile may have in flight for one campaign at once, however many agents
    /// are free.
    /// </summary>
    public int MaxCallsInFlight { get; set; } = PredictiveDialingDefaults.CallsInFlight;

    /// <summary>
    /// Gets or sets the fewest settled calls the answer rate must be measured over before over-dialing trusts it; until
    /// then the profile dials one call per reserved agent.
    /// </summary>
    public int AnswerRateSampleFloor { get; set; } = PredictiveDialingDefaults.AnswerRateSampleFloor;

    /// <summary>
    /// Gets or sets the length, in minutes, of the rolling window the answer rate is measured over.
    /// </summary>
    public int AnswerRateWindowMinutes { get; set; } = PredictiveDialingDefaults.AnswerRateWindowMinutes;

    /// <summary>
    /// Gets or sets a value indicating whether over-dialing counts agents who are expected to finish their current call
    /// or wrap-up before a new call is answered, as well as agents who are free now.
    /// </summary>
    public bool CreditAgentsFreeingUp { get; set; }

    /// <summary>
    /// Gets or sets the percentage of the agents expected to free up that over-dialing counts when
    /// <see cref="CreditAgentsFreeingUp"/> is enabled, from 0 to 100.
    /// </summary>
    public int FreeUpCreditPercent { get; set; } = PredictiveDialingDefaults.FreeUpCreditPercent;

    /// <summary>
    /// Gets or sets how long, in milliseconds, a person who answered an over-dialed call may wait for an agent to free up
    /// before the abandoned-call message is played, from 0 to <see cref="PredictiveDialingDefaults.MaxConnectWaitMilliseconds"/>.
    /// Zero plays the message as soon as no agent is free.
    /// </summary>
    public int ConnectWaitMilliseconds { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a call that was abandoned is tried again only with an agent reserved for
    /// it, so the same person is never abandoned twice.
    /// </summary>
    public bool AbandonedRetryRequiresAgent { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the agent's screens show each step of a call this profile's automated
    /// pacing places for them -- who is being dialed, the answer being screened, the agent being connected -- rather than
    /// only that they are waiting for a connected call.
    /// </summary>
    /// <remarks>
    /// Off by default, as most contact-center dialers work: most automated dials never reach a person, and the agent,
    /// held Reserved for each one, has nothing to do until one does and they are connected.
    /// </remarks>
    public bool ShowDialProgressToAgent { get; set; }

    /// <summary>
    /// Gets or sets the default Business Hours schedule used to evaluate outbound calls.
    /// </summary>
    public string CallingCalendarId { get; set; }

    /// <summary>
    /// Gets or sets region-specific Business Hours schedule overrides keyed by ISO 3166-1 alpha-2 region code.
    /// </summary>
    public IDictionary<string, string> RegionalCallingCalendarIds { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets a value indicating whether the dialer profile is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the UTC time the dialer profile was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the dialer profile was last modified.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
