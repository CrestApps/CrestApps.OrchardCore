namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// How a bonus or other supplemental pay paid apart from regular pay is withheld on when no flat rate is used.
/// </summary>
public enum IncomeTaxSupplementalBasis
{
    /// <summary>
    /// With the regular pay of the period: the tax on both less the tax on the regular pay, as in federal rules.
    /// </summary>
    Period,

    /// <summary>
    /// With a year of the regular pay: the year's tax with the supplemental pay less the year's tax without it, as in
    /// Delaware.
    /// </summary>
    Year,

    /// <summary>
    /// On its own, without the person's allowances, as in New Jersey.
    /// </summary>
    Alone,

    /// <summary>
    /// With a year of the regular pay and the year's earlier supplemental pay, whether it is paid apart or with regular
    /// pay, as in Massachusetts: a higher rate on a year's wages over an amount is reached by the year, not by the period.
    /// </summary>
    YearToDate,
}
