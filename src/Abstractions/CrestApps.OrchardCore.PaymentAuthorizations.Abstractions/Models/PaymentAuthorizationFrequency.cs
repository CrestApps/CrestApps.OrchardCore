namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// How often an authorization allows a charge. Periods are calendar periods in the site's time zone: a charge on the
/// last day of a month and one on the first day of the next are in two periods.
/// </summary>
public enum PaymentAuthorizationFrequency
{
    /// <summary>
    /// One charge, ever.
    /// </summary>
    Once = 0,

    /// <summary>
    /// Each week, from Monday to Sunday.
    /// </summary>
    Weekly = 1,

    /// <summary>
    /// Each two weeks, counted from the Monday of the week the authorization starts in.
    /// </summary>
    EveryTwoWeeks = 2,

    /// <summary>
    /// Each calendar month.
    /// </summary>
    Monthly = 3,

    /// <summary>
    /// Each calendar quarter.
    /// </summary>
    Quarterly = 4,

    /// <summary>
    /// Each calendar year.
    /// </summary>
    Yearly = 5,

    /// <summary>
    /// As charges fall due, without a limit on their number. The most one charge may take still applies.
    /// </summary>
    AsNeeded = 6,
}
