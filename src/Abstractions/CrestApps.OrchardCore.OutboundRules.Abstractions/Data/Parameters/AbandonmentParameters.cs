namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Abandonment"/>.
/// </summary>
public sealed class AbandonmentParameters
{
    /// <summary>
    /// Gets or sets the largest share of answered calls that may reach nobody, as a percentage.
    /// </summary>
    public double MaximumPercent { get; set; }

    /// <summary>
    /// Gets or sets the days it is measured over, up to and including today; ignored with
    /// <see cref="PerCalendarMonth"/>.
    /// </summary>
    public int WindowDays { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is measured over the calendar month.
    /// </summary>
    public bool PerCalendarMonth { get; set; }

    /// <summary>
    /// Gets or sets how soon after the greeting an agent has to be there, in seconds.
    /// </summary>
    public int ConnectWithinSeconds { get; set; }

    /// <summary>
    /// Gets or sets how long an unanswered call has to ring, in seconds.
    /// </summary>
    public int MinimumRingSeconds { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an abandoned call has to play a message that says who called.
    /// </summary>
    public bool MessageRequired { get; set; }
}
