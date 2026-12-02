namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// The kinds of value an income tax rule can take from each payer (<see cref="IncomeTaxRule.PayerValue"/>): a value the
/// agency assigned that payer, such as an unemployment insurance rate. The payer's module keeps the values and sends the
/// ones in effect on the pay date in <c>IncomeTaxRequest.PayerValues</c>, by the rule's tax code.
/// </summary>
public static class IncomeTaxPayerValueKinds
{
    /// <summary>
    /// The payer's rate, as a percent, replaces the rule's <see cref="IncomeTaxRule.Rate"/>: a flat rate rule, such as an
    /// unemployment insurance rate or Quebec's health services fund rate.
    /// </summary>
    public const string Rate = "Rate";

    /// <summary>
    /// The payer's multiplier replaces the rule's <see cref="IncomeTaxRule.ShareMultiplier"/>: a share of another tax,
    /// such as a reduced Employment Insurance employer rate (below 1.4 times the employee's premium).
    /// </summary>
    public const string Multiplier = "Multiplier";

    /// <summary>
    /// The kinds Taxation knows.
    /// </summary>
    public static readonly IReadOnlyList<string> All = [Rate, Multiplier];

    /// <summary>
    /// Gets the known kind with its usual casing, or <see langword="null"/> for none or an unknown one.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public static string Find(string kind)
        => string.IsNullOrWhiteSpace(kind) ? null : All.FirstOrDefault(known => string.Equals(known, kind.Trim(), StringComparison.OrdinalIgnoreCase));
}
