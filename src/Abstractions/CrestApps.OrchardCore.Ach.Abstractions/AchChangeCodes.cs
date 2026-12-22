using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The Nacha change codes of a notification of change, C01 to C13: what the receiving bank says to correct before the
/// next entry to the account.
/// </summary>
public static class AchChangeCodes
{
    /// <summary>
    /// Every change code, in order.
    /// </summary>
    public static readonly IReadOnlyList<string> All =
    [
        "C01", "C02", "C03", "C04", "C05", "C06", "C07", "C08", "C09", "C10", "C11", "C12", "C13",
    ];

    /// <summary>
    /// Returns whether a code is a Nacha change code.
    /// </summary>
    /// <param name="code">The code, such as C01.</param>
    /// <returns>Whether the code is known.</returns>
    public static bool IsKnown(string code)
        => code is not null && All.Contains(code, StringComparer.Ordinal);

    /// <summary>
    /// Describes a change code, or returns <see langword="null"/> for a code that is not a Nacha change code.
    /// </summary>
    /// <param name="code">The code, such as C01.</param>
    /// <param name="S">The localizer of the page.</param>
    /// <returns>The description, or <see langword="null"/>.</returns>
    public static LocalizedString Describe(string code, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(S);

        return code switch
        {
            "C01" => S["Incorrect account number"],
            "C02" => S["Incorrect routing number"],
            "C03" => S["Incorrect routing number and account number"],
            "C04" => S["Incorrect name"],
            "C05" => S["Incorrect transaction code"],
            "C06" => S["Incorrect account number and transaction code"],
            "C07" => S["Incorrect routing number, account number and transaction code"],
            "C08" => S["Incorrect foreign receiving bank identification"],
            "C09" => S["Incorrect individual ID number"],
            "C10" => S["Incorrect company name"],
            "C11" => S["Incorrect company identification"],
            "C12" => S["Incorrect company name and company identification"],
            "C13" => S["Addenda format error"],
            _ => null,
        };
    }
}
