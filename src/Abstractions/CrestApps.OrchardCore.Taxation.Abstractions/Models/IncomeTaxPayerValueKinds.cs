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
    /// The payer's amount for each hour worked replaces the rule's <see cref="IncomeTaxRule.HourlyAmount"/>, such as
    /// Washington's workers' compensation premium.
    /// </summary>
    public const string HourlyAmount = "HourlyAmount";

    /// <summary>
    /// The percent of the employee's tax the payer pays itself instead of taking it from pay, as many paid leave programs
    /// let an employer do. The part paid is a line of its own, paid by the employer, with the code
    /// <see cref="PaidCode"/> gives. Without a value the employee pays all of it.
    /// </summary>
    public const string PaidShare = "PaidShare";

    private const string PaidSuffix = "-PAID";

    /// <summary>
    /// The kinds Taxation knows.
    /// </summary>
    public static readonly IReadOnlyList<string> All = [Rate, Multiplier, HourlyAmount, PaidShare];

    /// <summary>
    /// Gets the code of the part of an employee's tax the payer paid itself.
    /// </summary>
    /// <param name="taxCode">The employee's tax, such as US-CO-FAMLI-EE.</param>
    /// <returns>The code, such as US-CO-FAMLI-EE-PAID.</returns>
    public static string PaidCode(string taxCode)
        => taxCode + PaidSuffix;

    /// <summary>
    /// Gets the tax a code is for: the employee's own, for the part of it the payer paid itself.
    /// </summary>
    /// <param name="taxCode">The code, such as US-CO-FAMLI-EE-PAID.</param>
    /// <returns>The tax's code, such as US-CO-FAMLI-EE.</returns>
    public static string TaxCodeOf(string taxCode)
        => IsPaidCode(taxCode) ? taxCode[..^PaidSuffix.Length] : taxCode;

    /// <summary>
    /// Gets whether a code is that of the part of an employee's tax the payer paid itself.
    /// </summary>
    /// <param name="taxCode">The code.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsPaidCode(string taxCode)
        => taxCode?.EndsWith(PaidSuffix, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Gets the known kind with its usual casing, or <see langword="null"/> for none or an unknown one.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public static string Find(string kind)
        => string.IsNullOrWhiteSpace(kind) ? null : All.FirstOrDefault(known => string.Equals(known, kind.Trim(), StringComparison.OrdinalIgnoreCase));
}
