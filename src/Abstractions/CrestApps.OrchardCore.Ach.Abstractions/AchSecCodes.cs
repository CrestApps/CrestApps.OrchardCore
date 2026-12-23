namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The Standard Entry Class codes of the batches this library writes. A batch holds entries of one class.
/// </summary>
public static class AchSecCodes
{
    /// <summary>
    /// Prearranged Payment and Deposit: a credit or debit to a consumer's account, such as payroll direct deposit or a
    /// recurring bill the consumer authorized in writing.
    /// </summary>
    public const string Ppd = "PPD";

    /// <summary>
    /// Corporate Credit or Debit: a credit or debit to a business's account, such as a vendor payment or a client
    /// invoice the business authorized.
    /// </summary>
    public const string Ccd = "CCD";

    /// <summary>
    /// Internet-Initiated/Mobile Entry: a debit to a consumer's account authorized online or on a mobile device, or a
    /// consumer-to-consumer credit.
    /// </summary>
    public const string Web = "WEB";

    /// <summary>
    /// Returns whether the library writes batches of a Standard Entry Class.
    /// </summary>
    /// <param name="code">The code, such as PPD.</param>
    /// <returns><see langword="true"/> for PPD, CCD and WEB.</returns>
    public static bool IsSupported(string code)
        => code is Ppd or Ccd or Web;
}
