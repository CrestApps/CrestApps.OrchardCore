using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// Tells the fields of a tax form that count people or statements from those that are money.
/// </summary>
internal static partial class PayrollTaxFormCounts
{
    private static readonly HashSet<string> _counting = new(["PEOPLE", "WORKERS", "HEADCOUNT", "RECIPIENTS"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Says whether a field is a count, shown as a whole number: its formula only calls functions that count.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsCount(TaxFormField field)
    {
        var called = FunctionPattern().Matches(field.Formula ?? string.Empty).Select(match => match.Groups[1].Value).ToList();

        return called.Count > 0 && called.All(_counting.Contains);
    }

    [GeneratedRegex(@"\b([A-Za-z]+)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex FunctionPattern();
}
