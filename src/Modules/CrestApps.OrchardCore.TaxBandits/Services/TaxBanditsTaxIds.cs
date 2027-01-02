namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Which kind a tax id is, from the way it is typed.
/// </summary>
internal static class TaxBanditsTaxIds
{
    /// <summary>
    /// The form of someone who gave no tax id.
    /// </summary>
    public const string None = "NA";

    /// <summary>
    /// A social security number.
    /// </summary>
    public const string SocialSecurity = "SSN";

    private const string Employer = "EIN";

    /// <summary>
    /// Gets the kind of a tax id, as TaxBandits names it.
    /// </summary>
    /// <param name="taxId">The tax id as typed.</param>
    /// <returns>The kind, or <see langword="null"/> when the way it is typed doesn't say.</returns>
    public static string KindOf(string taxId)
        => string.IsNullOrWhiteSpace(taxId)
            ? None
            : taxId.Trim().Split('-') switch
            {
                [{ Length: 2 } first, { Length: 7 } last] when IsNumber(first + last) => Employer,

                // A number that begins with 9 is never a social security number: 93 in the middle is for adoptions.
                [{ Length: 3 } first, { Length: 2 } middle, { Length: 4 } last] when IsNumber(first + middle + last) => first[0] != '9' ? SocialSecurity : middle == "93" ? "ATIN" : "ITIN",
                _ => null,
            };

    /// <summary>
    /// Gets whether the form asks for a first and a last name.
    /// </summary>
    /// <param name="kind">The kind of tax id.</param>
    /// <returns><see langword="true"/> for a person's number.</returns>
    public static bool IsPerson(string kind)
        => kind is not null and not None and not Employer;

    private static bool IsNumber(string value)
        => value.All(char.IsAsciiDigit);
}
