namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The codes of the Standard Occupational Classification, as the wage reports of some states ask for them.
/// </summary>
public static class OccupationCodes
{
    private const string Shape = "00-0000";

    /// <summary>
    /// Gets whether a text has the shape of a code: two digits, a dash and four digits.
    /// </summary>
    /// <param name="code">The text.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public static bool IsCode(string code)
        => code?.Length == Shape.Length && !code.Where((character, index) => Shape[index] == '0' ? !char.IsAsciiDigit(character) : character != Shape[index]).Any();
}
