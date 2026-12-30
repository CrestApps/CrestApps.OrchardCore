namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// What the state a person lives in does when another state, where they work, withholds from the same wages.
/// </summary>
public enum IncomeTaxResidentCredit
{
    /// <summary>
    /// Nothing: its tax is withheld in full too.
    /// </summary>
    None,

    /// <summary>
    /// Only what its tax is over the other state's is withheld, as in New York, New Jersey and California.
    /// </summary>
    Difference,

    /// <summary>
    /// Wages the other state withholds from aren't withheld on, as in Georgia, Illinois and Pennsylvania.
    /// </summary>
    NotWithheld,
}
