namespace CrestApps.OrchardCore.Eft;

/// <summary>
/// Canadian bank numbers. An EFT file holds a zero, the institution (3 digits) and the branch transit (5 digits). A cheque
/// prints the transit first, then the institution.
/// </summary>
public static class CanadianInstitutionNumbers
{
    private const int TransitLength = 5;
    private const int InstitutionLength = 3;

    /// <summary>
    /// Reads a number as people type it and gives the form a file holds. The dash (or a space) says which part is which, so
    /// eight digits without one are refused: nothing tells <c>12345-001</c> from <c>123-45001</c>, which is another bank.
    /// </summary>
    /// <param name="value">The transit and institution (<c>12345-001</c>), the institution and transit (<c>001-12345</c>), or the nine digits of a file, which start with a zero.</param>
    /// <param name="number">The nine digits a file holds.</param>
    /// <returns><see langword="true"/> when the value has one of these forms.</returns>
    public static bool TryNormalize(string value, out string number)
    {
        number = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split(['-', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        value = parts switch
        {
            [{ Length: Cpa005Format.InstitutionNumberLength } whole] => whole,
            [{ Length: TransitLength } transit, { Length: InstitutionLength } institution] => string.Concat("0", institution, transit),
            [{ Length: InstitutionLength } institution, { Length: TransitLength } transit] => string.Concat("0", institution, transit),
            _ => null,
        };

        if (value is null || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        if (value[0] != '0' || value.Substring(1, 3) == "000")
        {
            return false;
        }

        number = value;

        return true;
    }

    /// <summary>
    /// Splits the nine digits a file holds into the institution and the transit.
    /// </summary>
    /// <param name="number">The nine digits.</param>
    /// <param name="institution">The institution's three digits.</param>
    /// <param name="transit">The branch transit's five digits.</param>
    /// <returns><see langword="true"/> when the number has that form.</returns>
    public static bool TrySplit(string number, out string institution, out string transit)
    {
        institution = null;
        transit = null;

        if (number?.Length != Cpa005Format.InstitutionNumberLength || !TryNormalize(number, out _))
        {
            return false;
        }

        institution = number.Substring(1, InstitutionLength);
        transit = number.Substring(1 + InstitutionLength);

        return true;
    }
}
