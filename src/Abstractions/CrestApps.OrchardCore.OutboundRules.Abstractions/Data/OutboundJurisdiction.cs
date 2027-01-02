namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// A place with rules of its own, or one known to have none.
/// </summary>
public sealed class OutboundJurisdiction
{
    /// <summary>
    /// Gets or sets the code: a country (<c>US</c>) or a country with its state or province (<c>US-FL</c>).
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets how well its rules are known.
    /// </summary>
    public OutboundJurisdictionCoverage Coverage { get; set; }

    /// <summary>
    /// Gets or sets every time zone used in it, as IANA names.
    /// </summary>
    public string[] TimeZoneIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the languages a disclosure has to be made in, as culture names; the first is the default.
    /// </summary>
    public string[] Languages { get; set; } = [];

    /// <summary>
    /// Gets or sets what the coverage is based on, such as the list that names no rule for the place.
    /// </summary>
    public OutboundRuleSource[] Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a lawyer agreed that the place has no rules of its own, when its coverage is
    /// <see cref="OutboundJurisdictionCoverage.CountryOnly"/>.
    /// </summary>
    public OutboundRuleReview Review { get; set; }

    /// <summary>
    /// Gets or sets what the reviewer is asked to decide.
    /// </summary>
    public string[] Questions { get; set; } = [];

    /// <summary>
    /// Gets or sets the hash of what is said about the place, which a confirmation of a review names. The loader fills it
    /// in; a file doesn't hold it.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets the legal holidays of the place.
    /// </summary>
    public OutboundHoliday[] Holidays { get; set; } = [];

    /// <summary>
    /// Gets or sets the last day the holidays are known for, when some of them are proclaimed each year.
    /// </summary>
    public DateOnly? HolidaysKnownUntil { get; set; }
}
