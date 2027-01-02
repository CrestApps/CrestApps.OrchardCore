namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// The constants of the Rates module.
/// </summary>
public static partial class RatesConstants
{
    /// <summary>
    /// The YesSql collection work roles and rate cards are kept in.
    /// </summary>
    public const string CollectionName = "Rates";

    /// <summary>
    /// The code (or name) of the Time Tracker category a billed stage counts toward. A stage outside it bills zero; with
    /// no such category, every stage is billed.
    /// </summary>
    public const string BillableCategory = "Billable";
}
