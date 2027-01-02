namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The host's settings of the gate, in the configuration section <c>CrestApps:OutboundRules</c>. None of them lets
/// through what the rules refuse, except a family that only records while a site is moved over.
/// </summary>
public sealed class OutboundRulesOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "CrestApps:OutboundRules";

    /// <summary>
    /// The shortest time a permit may be valid.
    /// </summary>
    public const int MinimumPermitSeconds = 5;

    /// <summary>
    /// The longest time a permit may be valid.
    /// </summary>
    public const int MaximumPermitSeconds = 120;

    /// <summary>
    /// How long decisions are kept when the host doesn't say, in days: five years.
    /// </summary>
    public const int DefaultRetentionDays = 1827;

    /// <summary>
    /// The shortest time decisions are kept, in days: two years, in which most claims are made.
    /// </summary>
    public const int MinimumRetentionDays = 731;

    /// <summary>
    /// Gets or sets how long a permit is valid, from <see cref="MinimumPermitSeconds"/> to
    /// <see cref="MaximumPermitSeconds"/>.
    /// </summary>
    public int PermitSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many minutes to wait before a contact is asked about again when a fact couldn't be read.
    /// </summary>
    public int RetryMinutes { get; set; } = 10;

    /// <summary>
    /// Gets or sets the rule families that record what they would refuse, and refuse nothing. It is for moving a busy
    /// site over step by step. What a person said, the do-not-call lists and the destinations always refuse.
    /// </summary>
    public string[] RecordOnlyFamilies { get; set; } = [];

    /// <summary>
    /// Gets or sets how long decisions are kept, in days, and never less than <see cref="MinimumRetentionDays"/>.
    /// </summary>
    public int RetentionDays { get; set; } = DefaultRetentionDays;

    /// <summary>
    /// Gets how long a permit is valid, within its limits.
    /// </summary>
    public TimeSpan PermitLifetime => TimeSpan.FromSeconds(Math.Clamp(PermitSeconds, MinimumPermitSeconds, MaximumPermitSeconds));
}
