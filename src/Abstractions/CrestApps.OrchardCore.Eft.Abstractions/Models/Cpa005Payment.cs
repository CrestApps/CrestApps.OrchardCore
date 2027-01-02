namespace CrestApps.OrchardCore.Eft.Models;

/// <summary>
/// One payment of a file.
/// </summary>
public sealed class Cpa005Payment
{
    /// <summary>
    /// Gets or sets which way the money goes.
    /// </summary>
    public EftDirection Direction { get; set; }

    /// <summary>
    /// Gets or sets what the payment is for (<see cref="Cpa005TransactionCodes"/>).
    /// </summary>
    public string TransactionCode { get; set; }

    /// <summary>
    /// Gets or sets the amount, more than zero, in whole cents.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the day the payee has the money, or the payor pays it.
    /// </summary>
    public DateOnly FundsDate { get; set; }

    /// <summary>
    /// Gets or sets the bank and branch of the other side, in either form <see cref="CanadianInstitutionNumbers"/> reads.
    /// </summary>
    public string InstitutionNumber { get; set; }

    /// <summary>
    /// Gets or sets the other side's account number.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the other side's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the originator's own reference, which a returned payment names.
    /// </summary>
    public string CrossReference { get; set; }

    /// <summary>
    /// Gets or sets free text for the originator's use.
    /// </summary>
    public string Sundry { get; set; }
}
