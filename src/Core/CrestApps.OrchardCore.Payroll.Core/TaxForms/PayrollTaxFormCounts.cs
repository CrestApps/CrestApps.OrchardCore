using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// Tells the fields of a tax form that count people or statements from those that are money.
/// </summary>
internal static partial class PayrollTaxFormCounts
{
    private static readonly HashSet<string> _counting = new(["PEOPLE", "PEOPLEWITHHELD", "WORKERS", "HEADCOUNT", "RECIPIENTS"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the fields of a form that are counts, shown as whole numbers: those that are one, and those that only add such
    /// fields up.
    /// </summary>
    /// <param name="fields">The form's fields.</param>
    /// <returns>The numbers of the fields.</returns>
    public static IReadOnlySet<string> Of(IEnumerable<TaxFormField> fields)
    {
        var all = (fields ?? []).Where(field => !string.IsNullOrEmpty(field.Number)).ToList();
        var counts = all.Where(IsCount).Select(field => field.Number).ToHashSet(StringComparer.OrdinalIgnoreCase);

        while (all.FirstOrDefault(field => !counts.Contains(field.Number) && IsSumOf(field.Formula, counts)) is { } sum)
        {
            counts.Add(sum.Number);
        }

        return counts;
    }

    private static bool IsSumOf(string formula, HashSet<string> counts)
        => SumPattern().IsMatch(formula ?? string.Empty) && FieldPattern().Matches(formula).All(match => counts.Contains(match.Groups[1].Value));

    /// <summary>
    /// Says whether a field is a count by itself: it is marked as one, or its formula only calls functions that count.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsCount(TaxFormField field)
    {
        if (field.IsCount)
        {
            return true;
        }

        var called = FunctionPattern().Matches(field.Formula ?? string.Empty).Select(match => match.Groups[1].Value).ToList();

        return called.Count > 0 && called.All(_counting.Contains);
    }

    [GeneratedRegex(@"\b([A-Za-z]+)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex FunctionPattern();

    [GeneratedRegex(@"^\s*\[[^\]]+\](\s*\+\s*\[[^\]]+\])*\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SumPattern();

    [GeneratedRegex(@"\[([^\]]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex FieldPattern();
}
