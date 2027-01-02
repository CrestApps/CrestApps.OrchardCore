using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// What a site adds to the law. Every value can only make the rules stricter.
/// </summary>
public sealed class OutboundRulesSettings
{
    /// <summary>
    /// How long decisions are kept when the site doesn't say, in days: five years.
    /// </summary>
    public const int DefaultRetentionDays = 1827;

    /// <summary>
    /// The shortest time decisions are kept, in days: two years, in which most claims are made.
    /// </summary>
    public const int MinimumRetentionDays = 731;

    /// <summary>
    /// Gets or sets the business hours schedule people may be contacted in, besides the law's hours.
    /// </summary>
    public string CallingScheduleId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the schedule's hours are at the person's place instead of in the
    /// schedule's own time zone.
    /// </summary>
    public bool CallingScheduleAtPersonsPlace { get; set; } = true;

    /// <summary>
    /// Gets or sets how many times a person may be contacted in <see cref="AttemptWindowHours"/>.
    /// </summary>
    public int? MaximumAttempts { get; set; }

    /// <summary>
    /// Gets or sets the hours <see cref="MaximumAttempts"/> counts over.
    /// </summary>
    public int AttemptWindowHours { get; set; } = 24;

    /// <summary>
    /// Gets or sets the largest share of answered calls that may reach nobody, as a percentage.
    /// </summary>
    public double? MaximumAbandonmentPercent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a stop on one channel stops every channel.
    /// </summary>
    public bool StopAppliesToEveryChannel { get; set; }

    /// <summary>
    /// Gets or sets how many days a request for a callback counts.
    /// </summary>
    public int? CallbackRequestDays { get; set; }

    /// <summary>
    /// Gets or sets how many days a registry copy may be old.
    /// </summary>
    public int? RegistryCopyDays { get; set; }

    /// <summary>
    /// Gets or sets numbers that belong to somebody else who allowed the site to show them, in E.164 form.
    /// </summary>
    public string[] VerifiedCallerIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the purpose of a call somebody dials by hand. Anything but
    /// <see cref="ConsentPurposes.Marketing"/> is a claim the site makes, and is recorded as one.
    /// </summary>
    public string HandDialedPurpose { get; set; } = ConsentPurposes.Marketing;

    /// <summary>
    /// Gets or sets who chose <see cref="HandDialedPurpose"/>.
    /// </summary>
    public string HandDialedPurposeClaimedBy { get; set; }

    /// <summary>
    /// Gets or sets how long decisions are kept, in days.
    /// </summary>
    public int RetentionDays { get; set; } = DefaultRetentionDays;
}
