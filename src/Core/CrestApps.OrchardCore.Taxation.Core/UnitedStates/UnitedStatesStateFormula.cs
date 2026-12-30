using System.Globalization;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The names of the amounts and tables of the state formula (<see cref="UnitedStatesStateFormulaWithholdingMethod"/>).
/// Each may be given as an amount (<see cref="IncomeTaxRule.Parameters"/>) or as a table by the year's wages
/// (<see cref="IncomeTaxRule.Tables"/>), and each may be narrowed: <c>Name.Status</c> for one filing status or
/// certificate code, <c>Name.Status.3+</c> for that status from three allowances on, and <c>/26</c> at the end for an
/// amount of one of 26 pay periods instead of a year. The most specific one there is applies.
/// </summary>
public static class UnitedStatesStateFormulaKeys
{
    /// <summary>The table of the brackets of a year's taxable wages; with none, the tax is <see cref="Rate"/>.</summary>
    public const string Brackets = "Brackets";

    /// <summary>The percent of the taxable wages, for a tax with one rate.</summary>
    public const string Rate = "Rate";

    /// <summary>
    /// A percent added to the brackets' or the rate, by the local code on the certificate (<c>LocalRate.Code</c>), for a
    /// county's tax withheld with the state's.
    /// </summary>
    public const string LocalRate = "LocalRate";

    /// <summary>The percent of the wages withheld until the person gives a certificate.</summary>
    public const string NoCertificateRate = "NoCertificateRate";

    /// <summary>The percent of the wages withheld when the person chose none, for a state whose certificate chooses one.</summary>
    public const string DefaultChosenRate = "DefaultChosenRate";

    /// <summary>The year's wages at or under which nothing is withheld.</summary>
    public const string NoTaxThreshold = "NoTaxThreshold";

    /// <summary>The year's wages under which nothing is withheld; at the amount itself, tax is withheld.</summary>
    public const string NoTaxBelow = "NoTaxBelow";

    /// <summary>The standard deduction.</summary>
    public const string StandardDeduction = "StandardDeduction";

    /// <summary>The personal exemption of a filing status or certificate code, for a certificate that counts no exemptions.</summary>
    public const string PersonalExemption = "PersonalExemption";

    /// <summary>The percent of the year's wages deducted.</summary>
    public const string PercentDeduction = "PercentDeduction";

    /// <summary>The least the percent deduction is.</summary>
    public const string PercentDeductionMinimum = "PercentDeductionMinimum";

    /// <summary>The most the percent deduction is.</summary>
    public const string PercentDeductionMaximum = "PercentDeductionMaximum";

    /// <summary>The allowances a person must claim to get the percent deduction.</summary>
    public const string PercentDeductionFromAllowances = "PercentDeductionFromAllowances";

    /// <summary>The most of the taxes named by <see cref="IncomeTaxRule.DeductedTaxCodes"/> deducted in a year; with none given, all of them.</summary>
    public const string DeductedTaxesLimit = "DeductedTaxesLimit";

    /// <summary>
    /// What each allowance lowers the year's wages by. <c>Allowance:Field</c> does it for another count on the
    /// certificate, such as <c>Allowance:Dependents</c>.
    /// </summary>
    public const string Allowance = "Allowance";

    /// <summary>What each of the first allowances lowers the year's wages by, when it differs from the others.</summary>
    public const string FirstAllowance = "FirstAllowance";

    /// <summary>How many allowances are first ones; one when not given.</summary>
    public const string FirstAllowances = "FirstAllowances";

    /// <summary>The width of the ranges whose middle replaces the taxable wages.</summary>
    public const string MidpointRange = "MidpointRange";

    /// <summary>The taxable wages from which the exact amount is used instead of the middle of its range.</summary>
    public const string MidpointBelow = "MidpointBelow";

    /// <summary>What the year's tax is rounded to before anything is added or credited, such as 1 for a whole dollar.</summary>
    public const string RoundTaxTo = "RoundTaxTo";

    /// <summary>An amount added to the year's tax, such as the benefit of the lowest rate taken back from high wages.</summary>
    public const string AddedTax = "AddedTax";

    /// <summary>A second amount added to the year's tax (a recapture).</summary>
    public const string Recapture = "Recapture";

    /// <summary>The part of the year's tax credited, as a fraction of it.</summary>
    public const string CreditShare = "CreditShare";

    /// <summary>An amount credited to everyone against the year's tax.</summary>
    public const string Credit = "Credit";

    /// <summary>What each allowance lowers the year's tax by; <c>AllowanceCredit:Field</c> for another count on the certificate.</summary>
    public const string AllowanceCredit = "AllowanceCredit";

    /// <summary>
    /// The percent of the wages under which the tax is compared with <see cref="MinimumShare"/> of what the same person
    /// with <see cref="MinimumAllowances"/> pays.
    /// </summary>
    public const string MinimumCheckRate = "MinimumCheckRate";

    /// <summary>The percent of the reference tax that is the least withheld.</summary>
    public const string MinimumShare = "MinimumShare";

    /// <summary>The allowances of the reference tax.</summary>
    public const string MinimumAllowances = "MinimumAllowances";

    /// <summary>What the pay's tax is rounded to, such as 1 for the nearest whole dollar; cents when not given.</summary>
    public const string RoundTo = "RoundTo";

    /// <summary>1 when the pay's tax is cut off, not rounded, to what it is rounded to.</summary>
    public const string RoundDown = "RoundDown";

    /// <summary>1 when a person with no status of their own on file is withheld on by the federal Form W-4.</summary>
    public const string ReadsFederalForm = "ReadsFederalForm";
}

/// <summary>
/// State income tax withholding by the steps the states' formulas share, with every amount as data: the pay times the
/// periods in a year; nothing at low wages; less the standard deduction, a percent deduction, the federal and other
/// taxes the state lets a person deduct, and the allowances and amounts of the certificate; the brackets or one rate;
/// plus what high wages take back; less credits; divided by the periods and rounded as the state says. An amount may
/// depend on the filing status, on the number of allowances and on the year's wages (a table), which covers deductions
/// and credits that phase out. A state that withholds this way is a rule with its year's figures, never code.
/// </summary>
/// <remarks>
/// A table is worked out as progressive brackets, unless one of its rows has a base amount: then a wage takes its row's
/// base amount plus the row's rate on what is over the row's start, as the states print a schedule or a list of steps.
/// </remarks>
public sealed class UnitedStatesStateFormulaWithholdingMethod : IIncomeTaxWithholdingMethod
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("United States state formula");

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _tables =
    [
        new(UnitedStatesStateFormulaKeys.Brackets, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Brackets of a year's taxable wages"), Required: false),
    ];

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _parameters =
    [
        new(UnitedStatesStateFormulaKeys.Rate, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Rate (percent), when there are no brackets"), Required: false),
        new(UnitedStatesStateFormulaKeys.NoCertificateRate, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Rate (percent) with no certificate on file"), Required: false),
        new(UnitedStatesStateFormulaKeys.DefaultChosenRate, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Rate (percent) when the person chose none"), Required: false),
        new(UnitedStatesStateFormulaKeys.NoTaxThreshold, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Yearly wages at or under which nothing is withheld"), Required: false),
        new(UnitedStatesStateFormulaKeys.NoTaxBelow, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Yearly wages under which nothing is withheld"), Required: false),
        new(UnitedStatesStateFormulaKeys.StandardDeduction, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Standard deduction"), Required: false),
        new(UnitedStatesStateFormulaKeys.PersonalExemption, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Personal exemption"), Required: false),
        new(UnitedStatesStateFormulaKeys.PercentDeduction, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Deduction as a percent of wages"), Required: false),
        new(UnitedStatesStateFormulaKeys.PercentDeductionMinimum, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Least percent deduction"), Required: false),
        new(UnitedStatesStateFormulaKeys.PercentDeductionMaximum, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Most percent deduction"), Required: false),
        new(UnitedStatesStateFormulaKeys.PercentDeductionFromAllowances, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Allowances needed for the percent deduction"), Required: false),
        new(UnitedStatesStateFormulaKeys.DeductedTaxesLimit, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Most of the deducted taxes a year"), Required: false),
        new(UnitedStatesStateFormulaKeys.Allowance, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Each allowance lowers the wages by"), Required: false),
        new(UnitedStatesStateFormulaKeys.FirstAllowance, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Each first allowance lowers the wages by"), Required: false),
        new(UnitedStatesStateFormulaKeys.FirstAllowances, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Number of first allowances"), Required: false),
        new(UnitedStatesStateFormulaKeys.MidpointRange, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Range whose middle replaces the taxable wages"), Required: false),
        new(UnitedStatesStateFormulaKeys.MidpointBelow, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Taxable wages from which the exact amount is used"), Required: false),
        new(UnitedStatesStateFormulaKeys.RoundTaxTo, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("The year's tax is rounded to"), Required: false),
        new(UnitedStatesStateFormulaKeys.AddedTax, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Added to the year's tax"), Required: false),
        new(UnitedStatesStateFormulaKeys.Recapture, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Recaptured from high wages"), Required: false),
        new(UnitedStatesStateFormulaKeys.CreditShare, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Part of the year's tax credited (a fraction)"), Required: false),
        new(UnitedStatesStateFormulaKeys.Credit, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Credit against the year's tax"), Required: false),
        new(UnitedStatesStateFormulaKeys.AllowanceCredit, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Each allowance lowers the tax by"), Required: false),
        new(UnitedStatesStateFormulaKeys.MinimumCheckRate, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Percent of wages under which a least amount is checked"), Required: false),
        new(UnitedStatesStateFormulaKeys.MinimumShare, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Least amount, as a percent of the tax with the allowances below"), Required: false),
        new(UnitedStatesStateFormulaKeys.MinimumAllowances, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Allowances of the least amount"), Required: false),
        new(UnitedStatesStateFormulaKeys.RoundTo, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("The pay's tax is rounded to"), Required: false),
        new(UnitedStatesStateFormulaKeys.RoundDown, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Cut off instead of rounded (1 for yes)"), Required: false),
        new(UnitedStatesStateFormulaKeys.ReadsFederalForm, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>("Reads the federal Form W-4 (1 for yes)"), Required: false),
    ];

    /// <inheritdoc />
    public string Name => UnitedStatesIncomeTax.StateFormulaMethod;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Tables => _tables;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Parameters => _parameters;

    /// <inheritdoc />
    public bool UsesOtherTaxes => true;

    /// <inheritdoc />
    /// <remarks>Every amount may also be a table by wages, so a table the rule names is offered under its own name.</remarks>
    public IReadOnlyList<IncomeTaxWithholdingInput> TablesOf(IncomeTaxRule rule)
        => WithNarrowed(_tables, rule?.Tables?.Keys);

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> ParametersOf(IncomeTaxRule rule)
        => WithNarrowed(_parameters, rule?.Parameters?.Keys);

    /// <inheritdoc />
    public async Task<decimal> CalculateAsync(IncomeTaxWithholdingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Income <= 0)
        {
            return 0m;
        }

        // An amount the person set, that replaces the calculation.
        if (context.AmountOrNull(UnitedStatesStateCertificates.Fields.FixedWithholding) is { } fixedAmount)
        {
            return Math.Max(0m, fixedAmount);
        }

        var formula = new Formula(context);

        if (!formula.HasStatus && formula.Parameter(UnitedStatesStateFormulaKeys.NoCertificateRate) is { } noCertificateRate)
        {
            return formula.Round(context.Income * noCertificateRate / 100m);
        }

        if (formula.Parameter(UnitedStatesStateFormulaKeys.DefaultChosenRate) is { } defaultChosenRate)
        {
            return formula.Round(context.Income * (context.AmountOrNull(UnitedStatesStateCertificates.Fields.WithholdingRate) ?? defaultChosenRate) / 100m);
        }

        var tax = await formula.TaxAsync(formula.Allowances, cancellationToken);

        // The least a pay is withheld on, unless the person proved that less is right.
        if (tax < context.Income * (formula.Parameter(UnitedStatesStateFormulaKeys.MinimumCheckRate) ?? 0m) / 100m
            && context.Value(UnitedStatesStateCertificates.Fields.LowerAmountDocumented) != "true")
        {
            var reference = await formula.TaxAsync((int)(formula.Parameter(UnitedStatesStateFormulaKeys.MinimumAllowances) ?? 0m), cancellationToken, certificateAmounts: false);

            tax = Math.Max(tax, reference * (formula.Parameter(UnitedStatesStateFormulaKeys.MinimumShare) ?? 0m) / 100m);
        }

        return Math.Max(0m, formula.Round(tax) - Math.Max(0m, context.Amount(UnitedStatesStateCertificates.Fields.ReducedWithholding)));
    }

    // The inputs of the method, then each narrowed name the rule gives a value for (one status, one count).
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
    private static List<IncomeTaxWithholdingInput> WithNarrowed(IReadOnlyList<IncomeTaxWithholdingInput> inputs, IEnumerable<string> keys)
        => [.. inputs, .. (keys ?? [])
            .Where(key => inputs.All(input => !string.Equals(input.Key, key, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .Select(key => new IncomeTaxWithholdingInput(key, LocalizationSource.Create<UnitedStatesStateFormulaWithholdingMethod>(key), Required: false))];
#pragma warning restore OCLOC103

    // One calculation: the certificate read once, and the most specific amount for it.
    private sealed class Formula
    {
        private readonly IncomeTaxWithholdingContext _context;
        private readonly int _periods;
        private readonly decimal _annual;
        private readonly List<string> _statuses;

        public Formula(IncomeTaxWithholdingContext context)
        {
            _context = context;
            _periods = Math.Max(1, context.PeriodsPerYear);
            _annual = context.Income * _periods;

            var federal = context.Parameter(UnitedStatesStateFormulaKeys.ReadsFederalForm) == 1m
                ? context.ElectionOf(UnitedStatesIncomeTax.Jurisdiction)
                : null;

            // The state's own certificate wins; a form from before 2020 counts allowances and may have its own amounts.
            var status = context.Value(UnitedStatesStateCertificates.Fields.RateTable) ?? context.Value(UnitedStatesStateCertificates.Fields.FilingStatus);
            var ownAllowances = context.Value(UnitedStatesStateCertificates.Fields.Allowances);
            var olderFederalForm = federal?.Value(UnitedStatesIncomeTax.Fields.FormYear) == "2019";

            if (status is null && federal is not null)
            {
                status = federal.Value(UnitedStatesIncomeTax.Fields.FilingStatus);
                ownAllowances ??= olderFederalForm ? federal.Value(UnitedStatesIncomeTax.Fields.Allowances) : null;
            }
            else
            {
                olderFederalForm = false;
            }

            HasStatus = !string.IsNullOrWhiteSpace(status);
            status ??= context.Value(UnitedStatesStateCertificateFields.HeadOfHousehold) == "true" ? UnitedStatesIncomeTax.FilingStatuses.HeadOfHousehold : null;

            // "Married, but withhold at the higher single rate" is the single column of every state that offers it.
            status = string.IsNullOrWhiteSpace(status) || status == UnitedStatesStateCertificates.MarriedAtSingleRate
                ? UnitedStatesIncomeTax.FilingStatuses.Single
                : status.Trim();
            Allowances = Number(ownAllowances);
            _statuses = olderFederalForm ? [status + ".2019", status] : [status];
        }

        public int Allowances { get; }

        // Whether the certificate, the state's or the federal one it reads, says a status.
        public bool HasStatus { get; }

        public decimal Round(decimal amount)
        {
            var step = Parameter(UnitedStatesStateFormulaKeys.RoundTo) is { } to && to > 0 ? to : 0.01m;

            if (Parameter(UnitedStatesStateFormulaKeys.RoundDown) == 1m)
            {
                return Math.Floor(amount / step) * step;
            }

            // Cents are left to the caller, which works out a second pay of a period as a difference.
            return step == 0.01m ? amount : Math.Round(amount / step, MidpointRounding.AwayFromZero) * step;
        }

        // The tax of the pay period, before it is rounded.
        public async Task<decimal> TaxAsync(int allowances, CancellationToken cancellationToken, bool certificateAmounts = true)
        {
            if (await AmountAsync(UnitedStatesStateFormulaKeys.NoTaxThreshold, cancellationToken) is { } threshold && _annual <= threshold
                || await AmountAsync(UnitedStatesStateFormulaKeys.NoTaxBelow, cancellationToken) is { } floor && _annual < floor)
            {
                return 0m;
            }

            var taxable = _annual
                - (await AmountAsync(UnitedStatesStateFormulaKeys.StandardDeduction, cancellationToken) ?? 0m)
                - (await AmountAsync(UnitedStatesStateFormulaKeys.PersonalExemption, cancellationToken) ?? 0m)
                - PercentDeduction(allowances)
                - await DeductedTaxesAsync(cancellationToken)
                - await AllowancesAsync(allowances, certificateAmounts, cancellationToken)
                - (certificateAmounts ? Math.Max(0m, _context.Amount(UnitedStatesStateCertificates.Fields.DeductionAmount)) : 0m);

            taxable = Midpoint(Math.Max(0m, taxable));

            var tax = await BracketTaxAsync(taxable, cancellationToken)
                + (taxable * LocalRate() / 100m)
                + (_annual * (IncomeTaxLocalCodes.RateOf(_context.Rule, _context.Election, IncomeTaxLocalCodes.WageRate) ?? 0m) / 100m);

            if (Parameter(UnitedStatesStateFormulaKeys.RoundTaxTo) is { } to && to > 0)
            {
                tax = Math.Round(tax / to, MidpointRounding.AwayFromZero) * to;
            }

            tax += (await AmountAsync(UnitedStatesStateFormulaKeys.AddedTax, cancellationToken) ?? 0m)
                + (await AmountAsync(UnitedStatesStateFormulaKeys.Recapture, cancellationToken) ?? 0m);
            tax *= 1m - Math.Clamp(await AmountAsync(UnitedStatesStateFormulaKeys.CreditShare, cancellationToken) ?? 0m, 0m, 1m);
            tax -= await AmountAsync(UnitedStatesStateFormulaKeys.Credit, cancellationToken) ?? 0m;
            tax -= await CreditsAsync(allowances, certificateAmounts, cancellationToken);

            // A division that doesn't come out even must not turn an exact half dollar into a little less than one.
            return Math.Round(Math.Max(0m, tax) / _periods, 10);
        }

        // The most specific amount of a name: for the status from a number of allowances, for the status, for everyone;
        // an amount of a pay period, when there is one, before the year's.
        public decimal? Parameter(string key)
        {
            foreach (var name in Names(key))
            {
                if (_context.Rule.Parameters?.TryGetValue(FormattableString.Invariant($"{name}/{_periods}"), out var period) == true)
                {
                    return period * _periods;
                }

                if (_context.Rule.Parameters?.TryGetValue(name, out var amount) == true)
                {
                    return amount;
                }
            }

            return null;
        }

        private static int Number(string value)
            => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? Math.Max(0, number) : 0;

        private IEnumerable<string> Names(string key)
        {
            foreach (var status in _statuses)
            {
                for (var count = Math.Min(Allowances, 10); count > 0; count--)
                {
                    yield return FormattableString.Invariant($"{key}.{status}.{count}+");
                }

                yield return $"{key}.{status}";
            }

            yield return key;
        }

        // The table of a name that is there, by the same order, and whether it is one of a pay period.
        private (string Key, bool PerPeriod)? TableOf(string key)
        {
            foreach (var name in Names(key))
            {
                var perPeriod = FormattableString.Invariant($"{name}/{_periods}");

                if (!string.IsNullOrEmpty(_context.Rule.Tables?.GetValueOrDefault(perPeriod)))
                {
                    return (perPeriod, true);
                }

                if (!string.IsNullOrEmpty(_context.Rule.Tables?.GetValueOrDefault(name)))
                {
                    return (name, false);
                }
            }

            return null;
        }

        // An amount that may depend on the year's wages.
        private async Task<decimal?> AmountAsync(string key, CancellationToken cancellationToken)
        {
            if (TableOf(key) is not { } table)
            {
                return Parameter(key);
            }

            return table.PerPeriod
                ? await _context.AmountAtAsync(table.Key, _context.Income, cancellationToken) * _periods
                : await _context.AmountAtAsync(table.Key, _annual, cancellationToken);
        }

        private async Task<decimal> BracketTaxAsync(decimal taxable, CancellationToken cancellationToken)
        {
            if (TableOf(UnitedStatesStateFormulaKeys.Brackets) is not { } table)
            {
                return taxable * (Parameter(UnitedStatesStateFormulaKeys.Rate) ?? 0m) / 100m;
            }

            return table.PerPeriod
                ? await _context.AmountAtAsync(table.Key, taxable / _periods, cancellationToken) * _periods
                : await _context.AmountAtAsync(table.Key, taxable, cancellationToken);
        }

        private decimal LocalRate()
        {
            var parameters = _context.Rule.Parameters;

            // A status with a rate of its own, such as Maryland's for a resident who works in a state without an agreement.
            if (parameters?.TryGetValue($"{UnitedStatesStateFormulaKeys.LocalRate}.{_statuses[^1]}", out var ofStatus) == true)
            {
                return ofStatus;
            }

            var home = IncomeTaxLocalCodes.RateOf(_context.Rule, _context.Election, IncomeTaxLocalCodes.Rate);
            var work = IncomeTaxLocalCodes.RateOf(_context.Rule, _context.Election, IncomeTaxLocalCodes.WorkRate);

            // Of the two places' rates, the higher.
            return home is null && work is null ? _context.Parameter(UnitedStatesStateFormulaKeys.LocalRate) : Math.Max(home ?? 0m, work ?? 0m);
        }

        private decimal PercentDeduction(int allowances)
        {
            if (Parameter(UnitedStatesStateFormulaKeys.PercentDeduction) is not { } percent
                || allowances < (Parameter(UnitedStatesStateFormulaKeys.PercentDeductionFromAllowances) ?? 0m))
            {
                return 0m;
            }

            var deduction = Math.Max(_annual * percent / 100m, Parameter(UnitedStatesStateFormulaKeys.PercentDeductionMinimum) ?? 0m);

            return Parameter(UnitedStatesStateFormulaKeys.PercentDeductionMaximum) is { } maximum ? Math.Min(deduction, maximum) : deduction;
        }

        private async Task<decimal> DeductedTaxesAsync(CancellationToken cancellationToken)
        {
            if (_context.Rule.DeductedTaxCodes is not { Count: > 0 } codes)
            {
                return 0m;
            }

            var yearly = Math.Max(0m, codes.Distinct(StringComparer.OrdinalIgnoreCase).Sum(_context.OtherTax)) * _periods;

            return await AmountAsync(UnitedStatesStateFormulaKeys.DeductedTaxesLimit, cancellationToken) is { } limit
                ? Math.Min(yearly, Math.Max(0m, limit))
                : yearly;
        }

        private async Task<decimal> AllowancesAsync(int allowances, bool certificateAmounts, CancellationToken cancellationToken)
        {
            var total = 0m;
            var others = allowances;

            if (Parameter(UnitedStatesStateFormulaKeys.FirstAllowance) is { } first)
            {
                var firsts = Math.Min(allowances, (int)(Parameter(UnitedStatesStateFormulaKeys.FirstAllowances) ?? 1m));

                total = firsts * first;
                others = allowances - firsts;
            }

            if (others > 0)
            {
                total += others * (await AmountAsync(UnitedStatesStateFormulaKeys.Allowance, cancellationToken) ?? 0m);
            }

            return total + (certificateAmounts ? await CountsAsync(UnitedStatesStateFormulaKeys.Allowance, cancellationToken) : 0m);
        }

        private async Task<decimal> CreditsAsync(int allowances, bool certificateAmounts, CancellationToken cancellationToken)
        {
            var total = allowances <= 0 ? 0m : allowances * (await AmountAsync(UnitedStatesStateFormulaKeys.AllowanceCredit, cancellationToken) ?? 0m);

            return certificateAmounts
                ? total + await CountsAsync(UnitedStatesStateFormulaKeys.AllowanceCredit, cancellationToken) + Math.Max(0m, _context.Amount(UnitedStatesStateCertificates.Fields.CreditAmount))
                : total;
        }

        // The other counts of the certificate the rule gives an amount for: Allowance:Dependents, AllowanceCredit:Children.
        private async Task<decimal> CountsAsync(string key, CancellationToken cancellationToken)
        {
            var prefix = key + ":";
            var fields = (_context.Rule.Parameters?.Keys ?? Enumerable.Empty<string>())
                .Concat(_context.Rule.Tables?.Keys ?? Enumerable.Empty<string>())
                .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                .Select(name => name[prefix.Length..].Split('.', '/')[0])
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var total = 0m;

            foreach (var field in fields)
            {
                var count = Number(_context.Value(field));

                if (count > 0)
                {
                    total += count * (await AmountAsync(prefix + field, cancellationToken) ?? 0m);
                }
            }

            return total;
        }

        // Taxable wages looked up as the middle of their range, up to a limit.
        private decimal Midpoint(decimal taxable)
            => taxable > 0 && Parameter(UnitedStatesStateFormulaKeys.MidpointRange) is { } range && range > 0
                && taxable < (Parameter(UnitedStatesStateFormulaKeys.MidpointBelow) ?? decimal.MaxValue)
                ? (Math.Floor(taxable / range) * range) + (range / 2m)
                : taxable;
    }
}
