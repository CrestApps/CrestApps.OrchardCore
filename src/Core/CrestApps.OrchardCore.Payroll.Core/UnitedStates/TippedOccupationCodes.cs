namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// How Forms W-2 and 1099-NEC take the codes of tipped occupations. The occupations are
/// <see cref="Models.TippedOccupation"/> records.
/// </summary>
public static class TippedOccupationCodes
{
    /// <summary>The most codes a statement has room for.</summary>
    public const int Maximum = 2;

    /// <summary>
    /// Gets whether a code has the shape of an occupation code: three digits.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>Whether it has.</returns>
    public static bool IsCode(string code)
        => code is { Length: 3 } && code.All(char.IsAsciiDigit);
}
