namespace CrestApps.OrchardCore.Eft.Models;

/// <summary>
/// Which way the money of a payment goes.
/// </summary>
public enum EftDirection
{
    /// <summary>
    /// To the payee (record type C).
    /// </summary>
    Credit,

    /// <summary>
    /// From the payor (record type D).
    /// </summary>
    Debit,
}
