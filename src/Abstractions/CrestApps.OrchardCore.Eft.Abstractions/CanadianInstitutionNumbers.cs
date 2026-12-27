namespace CrestApps.OrchardCore.Eft;

/// <summary>
/// Canadian bank numbers. An EFT file holds a zero, the institution (3 digits) and the branch transit (5 digits). A cheque
/// prints the transit first, then the institution.
/// </summary>
public static class CanadianInstitutionNumbers
{
    private const int TransitLength = 5;
    private const int ChequeFormLength = 8;

    /// <summary>
    /// Reads either form and gives the one a file holds.
    /// </summary>
    /// <param name="value">Digits only: nine that start with a zero, or the eight of a cheque with the transit first.</param>
    /// <param name="number">The nine digits a file holds.</param>
    /// <returns><see langword="true"/> when the value is one of the two forms.</returns>
    public static bool TryNormalize(string value, out string number)
    {
        number = null;

        if (string.IsNullOrEmpty(value) || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        if (value.Length == ChequeFormLength)
        {
            value = string.Concat("0", value.Substring(TransitLength), value.Substring(0, TransitLength));
        }

        if (value.Length != EftFormat.InstitutionNumberLength || value[0] != '0' || value.Substring(1, 3) == "000")
        {
            return false;
        }

        number = value;

        return true;
    }
}
