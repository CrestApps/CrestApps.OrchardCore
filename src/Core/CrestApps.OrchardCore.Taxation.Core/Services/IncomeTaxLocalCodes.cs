using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Local taxes whose rate goes by a code on the person's certificate: a county, a school district or a political
/// subdivision. One rule of the state holds every place's rate in <see cref="IncomeTaxRule.Parameters"/>, named
/// <c>LocalRate.Code</c>, so a year's official list is one rule.
/// </summary>
public static class IncomeTaxLocalCodes
{
    /// <summary>The certificate's field with the code of where the person lives.</summary>
    public const string HomeField = "LocalCode";

    /// <summary>The certificate's field with the code of where the person works.</summary>
    public const string WorkField = "WorkLocalCode";

    /// <summary>A percent of the taxable wages, by the code of the home (<c>LocalRate.Code</c>).</summary>
    public const string Rate = "LocalRate";

    /// <summary>A percent of the wages before any deduction or exemption, by the code of the home (<c>LocalWageRate.Code</c>).</summary>
    public const string WageRate = "LocalWageRate";

    /// <summary>
    /// A percent of the taxable wages, by the code of the place of work (<c>WorkLocalRate.Code</c>). The higher of it and
    /// <see cref="Rate"/> is withheld.
    /// </summary>
    public const string WorkRate = "WorkLocalRate";

    /// <summary>An amount a year, by the code of the place of work (<c>LocalYearlyAmount.Code</c>).</summary>
    public const string Yearly = "LocalYearlyAmount";

    /// <summary>The amount a year up to which <see cref="Yearly"/> is taken from one pay.</summary>
    public const string YearlyAtOnce = "LocalYearlyAmountAtOnce";

    /// <summary>1 when everyone the rule is for has a rate, so a pay can't be worked out without a code it knows.</summary>
    public const string Required = "LocalCodeRequired";

    private static readonly (string Name, string Field)[] _kinds =
    [
        (Rate, HomeField),
        (WageRate, HomeField),
        (WorkRate, WorkField),
        (Yearly, WorkField),
    ];

    /// <summary>
    /// Gets whether a rule holds the rates of local places by code. A state's own rule that adds a county's rate to its tax
    /// is one too.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether it does.</returns>
    public static bool Has(IncomeTaxRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return rule.Parameters is { Count: > 0 } parameters
            && parameters.Keys.Any(key => _kinds.Any(kind => key.Length > kind.Name.Length && key[kind.Name.Length] == '.' && key.StartsWith(kind.Name, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Gets whether a pay stops when the person has no code the rule knows.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsRequired(IncomeTaxRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return rule.Parameters?.TryGetValue(Required, out var required) == true && required == 1m;
    }

    /// <summary>
    /// Gets the code on a certificate the rule has no rate for.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="certificate">The person's certificate, or <see langword="null"/>.</param>
    /// <returns>The code, an empty string when the certificate has none, or <see langword="null"/> when every code it needs has a rate.</returns>
    public static string Missing(IncomeTaxRule rule, IncomeTaxElection certificate)
    {
        ArgumentNullException.ThrowIfNull(rule);

        foreach (var field in _kinds.Where(kind => HasKind(rule, kind.Name)).Select(kind => kind.Field).Distinct(StringComparer.Ordinal))
        {
            var code = certificate?.Value(field)?.Trim();

            if (string.IsNullOrEmpty(code))
            {
                return string.Empty;
            }

            if (!_kinds.Any(kind => kind.Field == field && rule.Parameters.ContainsKey($"{kind.Name}.{code}")))
            {
                return code;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the code whose rate or amount a line was worked out with: the place of work's when its rate is the higher one.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="certificate">The person's certificate, or <see langword="null"/>.</param>
    /// <returns>The code, or <see langword="null"/>.</returns>
    public static string Used(IncomeTaxRule rule, IncomeTaxElection certificate)
    {
        var home = Find(rule, certificate, Rate) ?? Find(rule, certificate, WageRate);
        var work = Find(rule, certificate, WorkRate) ?? Find(rule, certificate, Yearly);

        return work is { } there && (home is not { } here || there.Amount > here.Amount) ? there.Code : home?.Code;
    }

    /// <summary>
    /// Gets the amount a year of the place a person works in.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="certificate">The person's certificate, or <see langword="null"/>.</param>
    /// <returns>The amount, or <see langword="null"/> when the rule has none by code.</returns>
    public static decimal? YearlyAmount(IncomeTaxRule rule, IncomeTaxElection certificate)
        => Find(rule, certificate, Yearly)?.Amount ?? (HasKind(rule, Yearly) ? 0m : null);

    /// <summary>
    /// Gets the amount a year up to which it is taken from one pay.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The amount.</returns>
    public static decimal AtOnce(IncomeTaxRule rule)
        => rule?.Parameters?.GetValueOrDefault(YearlyAtOnce) ?? 0m;

    /// <summary>
    /// Gets the percent of a kind of rate for the person's code.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="certificate">The person's certificate, or <see langword="null"/>.</param>
    /// <param name="kind"><see cref="Rate"/>, <see cref="WageRate"/> or <see cref="WorkRate"/>.</param>
    /// <returns>The percent, or <see langword="null"/>.</returns>
    public static decimal? RateOf(IncomeTaxRule rule, IncomeTaxElection certificate, string kind)
        => Find(rule, certificate, kind)?.Amount;

    private static bool HasKind(IncomeTaxRule rule, string kind)
        => rule?.Parameters?.Keys.Any(key => key.Length > kind.Length && key[kind.Length] == '.' && key.StartsWith(kind, StringComparison.Ordinal)) == true;

    private static (string Code, decimal Amount)? Find(IncomeTaxRule rule, IncomeTaxElection certificate, string kind)
        => certificate?.Value(_kinds.First(candidate => candidate.Name == kind).Field)?.Trim() is { Length: > 0 } code
            && rule?.Parameters?.TryGetValue($"{kind}.{code}", out var amount) == true
                ? (code, amount)
                : null;
}
