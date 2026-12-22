using System.Globalization;
using CrestApps.OrchardCore.Ach.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The Nacha return reason codes, R01 to R85. Records keep the code only; its text is localized where it is shown.
/// </summary>
public static class AchReturnCodes
{
    /// <summary>
    /// Every return reason code, in order.
    /// </summary>
    public static readonly IReadOnlyList<string> All =
    [
        "R01", "R02", "R03", "R04", "R05", "R06", "R07", "R08", "R09", "R10",
        "R11", "R12", "R13", "R14", "R15", "R16", "R17", "R18", "R19", "R20",
        "R21", "R22", "R23", "R24", "R25", "R26", "R27", "R28", "R29", "R30",
        "R31", "R32", "R33", "R34", "R35", "R36", "R37", "R38", "R39", "R40",
        "R41", "R42", "R43", "R44", "R45", "R46", "R47", "R50", "R51", "R52",
        "R53", "R61", "R62", "R67", "R68", "R69", "R70", "R71", "R72", "R73",
        "R74", "R75", "R76", "R77", "R80", "R81", "R82", "R83", "R84", "R85",
    ];

    /// <summary>
    /// The codes that count as unauthorized returns toward the originator's unauthorized return rate.
    /// </summary>
    public static readonly IReadOnlyList<string> Unauthorized = ["R05", "R07", "R10", "R11", "R29", "R51"];

    /// <summary>
    /// The codes that count as administrative returns toward the originator's administrative return rate.
    /// </summary>
    public static readonly IReadOnlyList<string> Administrative = ["R02", "R03", "R04"];

    /// <summary>
    /// Returns whether a code is a Nacha return reason code.
    /// </summary>
    /// <param name="code">The code, such as R01.</param>
    /// <returns>Whether the code is known.</returns>
    public static bool IsKnown(string code)
        => code is not null && All.Contains(code, StringComparer.Ordinal);

    /// <summary>
    /// Returns the kind of return a code is: R61 to R70 dishonor a return, R71 to R79 contest a dishonored return, and
    /// any other code is a plain return. The two ranges include codes this table doesn't describe, such as R63 to R66:
    /// taking one for a plain return would say that a payment came back when it may not have.
    /// </summary>
    /// <param name="code">The code, such as R01.</param>
    /// <returns>The kind.</returns>
    public static AchReturnKind KindOf(string code)
        => code is ['R' or 'r', _, _] && int.TryParse(code.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number switch
            {
                >= 61 and <= 70 => AchReturnKind.Dishonored,
                >= 71 and <= 79 => AchReturnKind.Contested,
                _ => AchReturnKind.Return,
            }
            : AchReturnKind.Return;

    /// <summary>
    /// Describes a return code, or returns <see langword="null"/> for a code that is not a Nacha return reason code.
    /// </summary>
    /// <param name="code">The code, such as R01.</param>
    /// <param name="S">The localizer of the page.</param>
    /// <returns>The description, or <see langword="null"/>.</returns>
    public static LocalizedString Describe(string code, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(S);

        return code switch
        {
            "R01" => S["Insufficient funds"],
            "R02" => S["Account closed"],
            "R03" => S["No account, or the account can't be found"],
            "R04" => S["Invalid account number"],
            "R05" => S["Unauthorized debit to a consumer account"],
            "R06" => S["Returned at the originator's request"],
            "R07" => S["Authorization revoked"],
            "R08" => S["Payment stopped"],
            "R09" => S["Uncollected funds"],
            "R10" => S["The customer says the payment was not authorized"],
            "R11" => S["The entry does not match what was authorized"],
            "R12" => S["The account was sold to another bank"],
            "R13" => S["Invalid routing number"],
            "R14" => S["The account holder died"],
            "R15" => S["The beneficiary died"],
            "R16" => S["Account frozen"],
            "R17" => S["The entry could not be processed"],
            "R18" => S["Improper effective entry date"],
            "R19" => S["Amount field error"],
            "R20" => S["Not a transaction account"],
            "R21" => S["Invalid company identification"],
            "R22" => S["Invalid individual ID number"],
            "R23" => S["Credit refused by the receiver"],
            "R24" => S["Duplicate entry"],
            "R25" => S["Addenda error"],
            "R26" => S["Mandatory field error"],
            "R27" => S["Trace number error"],
            "R28" => S["Routing number check digit error"],
            "R29" => S["Corporate customer advises not authorized"],
            "R30" => S["The bank does not take part in check truncation"],
            "R31" => S["Permissible return entry"],
            "R32" => S["The bank can't settle the entry"],
            "R33" => S["Return of a destroyed check entry"],
            "R34" => S["The bank's participation is limited"],
            "R35" => S["Return of an improper debit entry"],
            "R36" => S["Return of an improper credit entry"],
            "R37" => S["The source document was presented for payment"],
            "R38" => S["Payment stopped on the source document"],
            "R39" => S["Improper source document"],
            "R40" => S["Return of an enrollment by a federal agency"],
            "R41" => S["Invalid transaction code in an enrollment"],
            "R42" => S["Routing number or check digit error in an enrollment"],
            "R43" => S["Invalid account number in an enrollment"],
            "R44" => S["Invalid individual ID number in an enrollment"],
            "R45" => S["Invalid name in an enrollment"],
            "R46" => S["Invalid representative payee indicator in an enrollment"],
            "R47" => S["Duplicate enrollment"],
            "R50" => S["State law affecting re-presented check acceptance"],
            "R51" => S["The re-presented check entry is ineligible or improper"],
            "R52" => S["Payment stopped on the item of a re-presented check entry"],
            "R53" => S["The item and its re-presented check entry were both presented"],
            "R61" => S["Misrouted return"],
            "R62" => S["Return of an erroneous or reversing debit"],
            "R67" => S["Duplicate return"],
            "R68" => S["Untimely return"],
            "R69" => S["Field errors in the return"],
            "R70" => S["Permissible return not accepted, or return not requested"],
            "R71" => S["Misrouted dishonored return"],
            "R72" => S["Untimely dishonored return"],
            "R73" => S["Timely original return"],
            "R74" => S["Corrected return"],
            "R75" => S["The return is not a duplicate"],
            "R76" => S["No errors found in the return"],
            "R77" => S["Dishonored return of an erroneous or reversing debit not accepted"],
            "R80" => S["International entry coding error"],
            "R81" => S["The bank does not take part in international entries"],
            "R82" => S["Invalid foreign receiving bank identification"],
            "R83" => S["The foreign receiving bank can't settle the entry"],
            "R84" => S["The entry was not processed by the gateway"],
            "R85" => S["Incorrectly coded outbound international payment"],
            _ => null,
        };
    }
}
