using System.Globalization;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Core.Canada;

/// <summary>
/// What the CRA's federal and provincial formulas share (T4127, Chapter 4, Option 1): the annual taxable income
/// A = P × (I − F5A) − HD − F1, with pre-tax deductions (F, F2, U1) already out of the period's income, the CPP or QPP
/// enhancement deduction split between periodic pay and a bonus, the credits for the pay's contributions, and the bonus
/// method (the year's tax with and without the bonus).
/// </summary>
internal sealed class CanadaPay
{
    private CanadaPay()
    {
    }

    /// <summary>Gets the pay periods in a year (P).</summary>
    public int Periods { get; private init; }

    /// <summary>Gets the period's regular income (I).</summary>
    public decimal Income { get; private init; }

    /// <summary>
    /// Gets the regular income of a period the bonus is added to when the payment has none of its own (a bonus paid
    /// alone), or zero.
    /// </summary>
    public decimal RegularIncome { get; private init; }

    /// <summary>Gets the payment's bonus or retroactive pay (B).</summary>
    public decimal Bonus { get; private init; }

    /// <summary>Gets the bonuses paid earlier in the year (B1).</summary>
    public decimal YearBonuses { get; private init; }

    /// <summary>Gets whether the person works in Quebec (QPP, QPIP and the federal abatement).</summary>
    public bool Quebec { get; private init; }

    /// <summary>Gets the CPP or QPP enhancement deduction from periodic pay (F5A or F5Q's periodic part).</summary>
    public decimal PeriodicEnhancement { get; private init; }

    /// <summary>Gets the CPP or QPP enhancement deduction from the bonus (F5B).</summary>
    public decimal BonusEnhancement { get; private init; }

    /// <summary>
    /// Gets the base pension contribution of a year the tax credit counts: periodic pay's (P × C × base ÷ rate) up to the
    /// year's, or all of the year's once the person has reached it.
    /// </summary>
    public decimal YearBasePension { get; private init; }

    /// <summary>
    /// Gets the EI premium of a year the tax credit counts: periodic pay's (P × EI) up to the year's, or all of the year's
    /// once the person has reached it.
    /// </summary>
    public decimal YearEmploymentInsurance { get; private init; }

    /// <summary>
    /// Gets the QPIP premium of a year the tax credit counts: periodic pay's (P × QPIP) up to the year's, or all of the
    /// year's once the person has reached it.
    /// </summary>
    public decimal YearParentalInsurance { get; private init; }

    /// <summary>
    /// Gets the payment with the contributions its bonus has in the year's credits too, for the year's tax with the bonus,
    /// or <see langword="null"/> without one.
    /// </summary>
    public CanadaPay WithBonus { get; private set; }

    /// <summary>
    /// Gets the payment with the contributions the year's earlier bonuses had in the year's credits, for the year's tax
    /// before this bonus, or <see langword="null"/> without one.
    /// </summary>
    public CanadaPay WithEarlierBonuses { get; private set; }

    /// <summary>Gets the CPP or QPP enhancement deduction the year's earlier bonuses had.</summary>
    public decimal EarlierBonusEnhancement { get; private init; }

    /// <summary>
    /// Gets the year of a person paid commissions who filed Form TD1X, or <see langword="null"/> for anyone else.
    /// </summary>
    public CanadaCommissionYear Commission { get; private init; }

    /// <summary>Gets the annual deduction for a prescribed zone (HD).</summary>
    public decimal PrescribedZone { get; private init; }

    /// <summary>Gets the other annual deductions authorized (F1).</summary>
    public decimal AnnualDeductions { get; private init; }

    /// <summary>Gets the annual taxable income of periodic pay (A).</summary>
    public decimal AnnualIncome
        => (Periods * (Income - PeriodicEnhancement)) - PrescribedZone - AnnualDeductions;

    /// <summary>
    /// Gets the annual taxable income of the regular pay the bonus method adds bonuses to: this payment's, or for a bonus
    /// paid alone, a year of the person's regular pay (without the enhancement deduction that pay would have, which
    /// withholds a little more on the bonus than PDOC does).
    /// </summary>
    public decimal AnnualRegularIncome
        => Income > 0 || RegularIncome <= 0 ? AnnualIncome : (Periods * RegularIncome) - PrescribedZone - AnnualDeductions;

    /// <summary>Gets the annual taxable income with the bonuses of the year before this one (step 2 of the bonus method).</summary>
    public decimal AnnualIncomeWithEarlierBonuses
        => AnnualRegularIncome + YearBonuses - EarlierBonusEnhancement;

    /// <summary>Gets the annual taxable income with this bonus too (step 1 of the bonus method).</summary>
    public decimal AnnualIncomeWithBonus
        => AnnualIncomeWithEarlierBonuses + Bonus - BonusEnhancement;

    /// <summary>
    /// Works out the tax of the payment from the tax of a year: periodic pay's over the periods and a bonus by the year's
    /// tax with and without it; a commission by the year the person estimated on Form TD1X; and a bonus that leaves the
    /// year's pay at or below the CRA's small total at its flat rate.
    /// </summary>
    /// <param name="context">The withholding context.</param>
    /// <param name="yearTaxAsync">The tax of a year's taxable income.</param>
    /// <returns>The tax of the payment.</returns>
    public async Task<decimal> TaxAsync(IncomeTaxWithholdingContext context, Func<CanadaPay, decimal, Task<decimal>> yearTaxAsync)
    {
        if (Commission is { } commission)
        {
            // The year's tax for each dollar of the year's remuneration, on this payment.
            var year = await yearTaxAsync(commission.Apply(this), commission.Remuneration - commission.Expenses - commission.Enhancement - PrescribedZone - AnnualDeductions);

            return Math.Max(0, year * (Income + Bonus) / commission.Remuneration);
        }

        // The tax of periodic pay and of the bonus are amounts of their own, each to the cent.
        var tax = Income > 0 ? Cents(await yearTaxAsync(this, AnnualIncome) / Periods) : 0m;

        if (Bonus > 0)
        {
            tax += IsSmallYear(context)
                ? Cents(context.Parameter(CanadaIncomeTax.Parameters.LumpSumRate) * Bonus)
                : Cents(Math.Max(0, await yearTaxAsync(WithBonus ?? this, AnnualIncomeWithBonus) - await yearTaxAsync(WithEarlierBonuses ?? this, AnnualIncomeWithEarlierBonuses)));
        }

        return Math.Max(0, tax);
    }

    /// <summary>
    /// Rounds an amount to the cent, as the CRA's calculator does with each term of a year's tax.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <returns>The rounded amount.</returns>
    public static decimal Cents(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    // Whether a year of the regular pay with the year's bonuses, this one too, is at or below the total under which a bonus
    // is withheld on at a flat rate.
    private bool IsSmallYear(IncomeTaxWithholdingContext context)
        => context.Rule.Parameters?.TryGetValue(CanadaIncomeTax.Parameters.LumpSumThreshold, out var threshold) == true
            && (Periods * (Income > 0 ? Income : RegularIncome)) + YearBonuses + Bonus <= threshold;

    /// <summary>
    /// Gets the payment with the contributions of a year of its own for the credits.
    /// </summary>
    /// <param name="pension">The base pension contribution of the year.</param>
    /// <param name="insurance">The EI premium of the year.</param>
    /// <param name="parental">The QPIP premium of the year.</param>
    /// <returns>The payment.</returns>
    public CanadaPay WithYearCredits(decimal pension, decimal insurance, decimal parental)
        => new()
        {
            Periods = Periods,
            Income = Income,
            Bonus = Bonus,
            Quebec = Quebec,
            YearBasePension = pension,
            YearEmploymentInsurance = insurance,
            YearParentalInsurance = parental,
            PrescribedZone = PrescribedZone,
            AnnualDeductions = AnnualDeductions,
        };

    /// <summary>
    /// Reads a payment for the CRA's formulas.
    /// </summary>
    /// <param name="context">The withholding context.</param>
    /// <returns>The payment.</returns>
    public static CanadaPay From(IncomeTaxWithholdingContext context)
    {
        var request = context.Request;
        var quebec = WorksInQuebec(request);
        var periods = Math.Max(1, context.PeriodsPerYear);
        var rate = quebec ? context.Parameter(CanadaIncomeTax.Parameters.QppRate) : context.Parameter(CanadaIncomeTax.Parameters.CppRate);
        var baseRate = quebec ? context.Parameter(CanadaIncomeTax.Parameters.QppBaseRate) : context.Parameter(CanadaIncomeTax.Parameters.CppBaseRate);
        var contribution = context.OtherTax(quebec ? CanadaIncomeTax.TaxCodes.Qpp : CanadaIncomeTax.TaxCodes.Cpp);
        var second = context.OtherTax(quebec ? CanadaIncomeTax.TaxCodes.Qpp2 : CanadaIncomeTax.TaxCodes.Cpp2);
        var insurance = context.OtherTax(quebec ? CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec : CanadaIncomeTax.TaxCodes.EmploymentInsurance);
        var parental = quebec ? context.OtherTax(CanadaIncomeTax.TaxCodes.Qpip) : 0m;

        // The part of the pay's contributions that comes from periodic pay, by the share of pensionable or insurable
        // earnings the bonus is (F5A = F5 × (PI − B) ÷ PI). A pension plan's deduction from the bonus lowers its tax, never
        // its contributions, so the bonus counts here before it.
        var pensionable = Total(request, IncomeTaxCategories.SocialInsurance, context.Income + context.SupplementalIncome);
        var insurable = Total(request, CanadaIncomeTax.Categories.InsurableEarnings, context.Income + context.SupplementalIncome);
        var bonus = context.SupplementalIncome;
        var pensionableBonus = Supplemental(request, IncomeTaxCategories.SocialInsurance, bonus);
        var insurableBonus = Supplemental(request, CanadaIncomeTax.Categories.InsurableEarnings, bonus);
        var pensionShare = pensionable > 0 ? Math.Max(0, pensionable - pensionableBonus) / pensionable : 1m;
        var insuranceShare = insurable > 0 ? Math.Max(0, insurable - insurableBonus) / insurable : 1m;
        var enhancement = (rate > 0 ? Cents(contribution * ((rate - baseRate) / rate)) : 0m) + second;
        var federal = request.Elections.FirstOrDefault(election => string.Equals(election.Jurisdiction, CanadaIncomeTax.Jurisdiction, StringComparison.OrdinalIgnoreCase));

        // The most of the year's base contribution and premium, and what was already taken toward them.
        var months = ContributionMonths.Of(federal, request.PayDate.Year);
        var pensionMaximum = context.Parameter(quebec ? CanadaIncomeTax.Parameters.QppBaseMaximum : CanadaIncomeTax.Parameters.CppBaseMaximum, decimal.MaxValue);
        var insuranceMaximum = context.Parameter(quebec ? CanadaIncomeTax.Parameters.EiQuebecMaximum : CanadaIncomeTax.Parameters.EiMaximum, decimal.MaxValue);
        var toDatePension = request.ToDate(quebec ? CanadaIncomeTax.TaxCodes.Qpp : CanadaIncomeTax.TaxCodes.Cpp).YearTax;
        var toDateInsurance = request.ToDate(quebec ? CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec : CanadaIncomeTax.TaxCodes.EmploymentInsurance).YearTax;

        // The base contribution's most is for the months the person owes it.
        if (pensionMaximum < decimal.MaxValue)
        {
            pensionMaximum *= months.Share;
        }

        // A bonus has no exemption, so its contribution is all of it at the rate; the rest is periodic pay's.
        var bonusContribution = Math.Min(contribution, Math.Min(pensionableBonus, pensionable) * rate);
        var periodicContribution = contribution - bonusContribution;
        var toDateParental = request.ToDate(CanadaIncomeTax.TaxCodes.Qpip).YearTax;

        // What the year's earlier bonuses contributed, when the person contributes at all.
        var earlierBonuses = bonus > 0 && request.YearSupplementalIncome.TryGetValue(IncomeTaxCategories.IncomeTax, out var earlier) ? earlier : 0m;
        var earlierPension = contribution + toDatePension > 0 ? earlierBonuses * rate : 0m;
        var earlierInsurance = insurance + toDateInsurance > 0 ? earlierBonuses * context.Parameter(quebec ? CanadaIncomeTax.Parameters.EiQuebecRate : CanadaIncomeTax.Parameters.EiRate) : 0m;
        var earlierParental = parental + toDateParental > 0 ? earlierBonuses * context.Parameter(CanadaIncomeTax.Parameters.QpipRate) : 0m;

        // The credits of a year of periodic pay, and with what bonuses contribute added to it.
        decimal Pension(decimal bonuses)
            => rate > 0
                ? YearPension(context, quebec, (periodicContribution * periods) + bonuses, toDatePension, contribution, rate, baseRate, pensionMaximum)
                : 0m;

        decimal Insurance(decimal bonuses)
            => YearCredit((insurance * insuranceShare * periods) + bonuses, toDateInsurance + insurance, insuranceMaximum);

        decimal Parental(decimal bonuses)
            => YearCredit((parental * insuranceShare * periods) + bonuses, toDateParental + parental, context.Parameter(CanadaIncomeTax.Parameters.QpipMaximum, decimal.MaxValue));

        var pay = new CanadaPay
        {
            Periods = periods,
            Income = context.Income,
            RegularIncome = bonus > 0 && context.Income <= 0 ? RegularIncomePerPeriod(request) : 0m,
            Bonus = bonus,
            YearBonuses = earlierBonuses,
            EarlierBonusEnhancement = rate > 0 ? Cents(earlierPension * ((rate - baseRate) / rate)) : 0m,
            Quebec = quebec,
            PeriodicEnhancement = Cents(enhancement * pensionShare),
            BonusEnhancement = Cents(enhancement * (1 - pensionShare)),
            YearBasePension = Pension(0),
            YearEmploymentInsurance = Insurance(0),
            YearParentalInsurance = Parental(0),
            Commission = CanadaCommissionYear.Of(context, federal, quebec, months.Share),
            PrescribedZone = Amount(federal, CanadaIncomeTax.Fields.PrescribedZone),
            AnnualDeductions = Amount(federal, CanadaIncomeTax.Fields.AnnualDeductions),
        };

        if (bonus > 0)
        {
            pay.WithEarlierBonuses = pay.WithYearCredits(Pension(earlierPension), Insurance(earlierInsurance), Parental(earlierParental));
            pay.WithBonus = pay.WithYearCredits(
                Pension(earlierPension + bonusContribution),
                Insurance(earlierInsurance + (insurance * (1 - insuranceShare))),
                Parental(earlierParental + (parental * (1 - insuranceShare))));
        }

        return pay;
    }

    /// <summary>
    /// Gets the person's regular income of a period sent with a payment that has none of its own, or zero.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The income.</returns>
    public static decimal RegularIncomePerPeriod(IncomeTaxRequest request)
        => request.RegularIncomePerPeriod is not null && request.RegularIncomePerPeriod.TryGetValue(IncomeTaxCategories.IncomeTax, out var income) ? Math.Max(0, income) : 0m;

    /// <summary>
    /// Gets whether the person's province of employment is Quebec. It is where they work, never where they live: a
    /// person living in Quebec and working in Ontario pays CPP, not QPP.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether it is.</returns>
    public static bool WorksInQuebec(IncomeTaxRequest request)
        => IncomeTaxRulesProvider.PlaceOfWork(request, CanadaIncomeTax.Quebec)?.Contains(CanadaIncomeTax.Quebec) == true;

    /// <summary>
    /// Gets a basic personal amount that falls with net income (the federal BPAF, Yukon's BPAYT, Manitoba's BPAMB), or
    /// the flat one, rounded to cents.
    /// </summary>
    /// <param name="context">The withholding context.</param>
    /// <param name="netIncome">The net income (A + HD).</param>
    /// <returns>The basic personal amount.</returns>
    public static decimal BasicAmount(IncomeTaxWithholdingContext context, decimal netIncome)
    {
        var amount = context.Parameter(CanadaIncomeTax.Parameters.BasicAmount);

        if (!context.Rule.Parameters.TryGetValue(CanadaIncomeTax.Parameters.BasicAmountReductionStart, out var start)
            || !context.Rule.Parameters.TryGetValue(CanadaIncomeTax.Parameters.BasicAmountReductionEnd, out var end)
            || end <= start)
        {
            return amount;
        }

        var minimum = context.Parameter(CanadaIncomeTax.Parameters.BasicAmountMinimum);

        if (netIncome <= start)
        {
            return amount;
        }

        if (netIncome >= end)
        {
            return minimum;
        }

        return Math.Round(amount - ((netIncome - start) * ((amount - minimum) / (end - start))), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Gets an amount of an election, or zero.
    /// </summary>
    /// <param name="election">The election.</param>
    /// <param name="name">The field.</param>
    /// <returns>The amount.</returns>
    public static decimal Amount(IncomeTaxElection election, string name)
        => AmountOrNull(election, name) ?? 0m;

    /// <summary>
    /// Gets an amount of an election, or <see langword="null"/> when none was given.
    /// </summary>
    /// <param name="election">The election.</param>
    /// <param name="name">The field.</param>
    /// <returns>The amount.</returns>
    public static decimal? AmountOrNull(IncomeTaxElection election, string name)
        => decimal.TryParse(election?.Value(name), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount) ? amount : null;

    // The base pension contribution of a year the credit counts. Someone who worked in Quebec and in another province
    // in the year contributed to both plans, whose base rates differ: what the other plan took counts as it was paid, and
    // only the rest of the year's most at this plan's rate. As the CRA's calculator does, once the two plans' contributions
    // as paid come to this plan's most, the credit is this plan's.
    private static decimal YearPension(IncomeTaxWithholdingContext context, bool quebec, decimal annualized, decimal toDate, decimal contribution, decimal rate, decimal baseRate, decimal maximum)
    {
        var share = baseRate / rate;
        var other = context.Request.ToDate(quebec ? CanadaIncomeTax.TaxCodes.Cpp : CanadaIncomeTax.TaxCodes.Qpp).YearTax;
        var otherRate = quebec ? context.Parameter(CanadaIncomeTax.Parameters.CppRate) : context.Parameter(CanadaIncomeTax.Parameters.QppRate);
        var otherBaseRate = quebec ? context.Parameter(CanadaIncomeTax.Parameters.CppBaseRate) : context.Parameter(CanadaIncomeTax.Parameters.QppBaseRate);

        if (other <= 0 || otherRate <= 0 || maximum == decimal.MaxValue || (toDate + other + contribution) * share >= maximum - 0.01m)
        {
            return YearCredit(annualized * share, (toDate + other + contribution) * share, maximum);
        }

        return YearCredit(
            annualized * share,
            (toDate + contribution + (other * rate / otherRate)) * share,
            maximum,
            maximum + (other * (otherBaseRate - baseRate) / otherRate));
    }

    // What a year's credit counts of a contribution: this pay's times the periods, never more than the year's most; all of
    // it once this pay reaches it, as the later pays of the year have none.
    private static decimal YearCredit(decimal annualized, decimal toDate, decimal maximum, decimal? counted = null)
        => maximum < decimal.MaxValue && toDate >= maximum - 0.01m ? counted ?? maximum : Math.Min(annualized, counted ?? maximum);

    /// <summary>
    /// Gets the bonus or retroactive pay of a payment that counts for a category of contributions.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="category">The category.</param>
    /// <param name="fallback">The amount when the request doesn't tell the category's income apart.</param>
    /// <returns>The amount.</returns>
    public static decimal Supplemental(IncomeTaxRequest request, string category, decimal fallback)
        => request.SupplementalIncome.TryGetValue(category, out var amount) ? amount : request.Income.ContainsKey(category) ? 0m : fallback;

    private static decimal Total(IncomeTaxRequest request, string category, decimal fallback)
    {
        var regular = request.Income.TryGetValue(category, out var income) ? income : (decimal?)null;
        var supplemental = request.SupplementalIncome.TryGetValue(category, out var extra) ? extra : 0m;

        return regular is { } value ? value + supplemental : fallback;
    }
}

/// <summary>
/// The year a person paid commissions estimated on Form TD1X: their total remuneration and expenses, and the
/// contributions a year of that remuneration has. The tax of a payment is the year's, by the part of the year's
/// remuneration it is.
/// </summary>
/// <param name="Remuneration">The year's estimated remuneration (TD1X).</param>
/// <param name="Expenses">The year's estimated commission expenses (TD1X).</param>
/// <param name="Pension">The base pension contribution of the year.</param>
/// <param name="Enhancement">The additional pension contributions of the year, a deduction.</param>
/// <param name="Insurance">The EI premium of the year.</param>
/// <param name="Parental">The QPIP premium of the year.</param>
internal sealed record CanadaCommissionYear(decimal Remuneration, decimal Expenses, decimal Pension, decimal Enhancement, decimal Insurance, decimal Parental)
{
    /// <summary>
    /// Reads the estimates of Form TD1X.
    /// </summary>
    /// <param name="context">The withholding context.</param>
    /// <param name="federal">The federal election.</param>
    /// <param name="quebec">Whether the person works in Quebec.</param>
    /// <param name="months">The part of the year CPP or QPP is owed.</param>
    /// <returns>The year, or <see langword="null"/> when the person gave no estimate.</returns>
    public static CanadaCommissionYear Of(IncomeTaxWithholdingContext context, IncomeTaxElection federal, bool quebec, decimal months)
    {
        var remuneration = CanadaPay.Amount(federal, CanadaIncomeTax.Fields.CommissionRemuneration);

        if (remuneration <= 0)
        {
            return null;
        }

        decimal Of(string key)
            => context.Parameter(key);

        var rate = Of(quebec ? CanadaIncomeTax.Parameters.QppRate : CanadaIncomeTax.Parameters.CppRate);
        var baseRate = Of(quebec ? CanadaIncomeTax.Parameters.QppBaseRate : CanadaIncomeTax.Parameters.CppBaseRate);
        var exemption = Of(CanadaIncomeTax.Parameters.PensionExemption);

        // The most contributory earnings are what the most of the base contribution is on. For a part of the year, the
        // exemption and the most are that part of the year's.
        var most = baseRate > 0 ? Of(quebec ? CanadaIncomeTax.Parameters.QppBaseMaximum : CanadaIncomeTax.Parameters.CppBaseMaximum) / baseRate : 0m;
        var contributory = Math.Clamp(remuneration - (exemption * months), 0m, most * months);
        var second = Math.Min(Math.Max(0m, remuneration - ((exemption + most) * months)) * Of(CanadaIncomeTax.Parameters.SecondPensionRate), Of(CanadaIncomeTax.Parameters.SecondPensionMaximum) * months);

        return new CanadaCommissionYear(
            remuneration,
            CanadaPay.Amount(federal, CanadaIncomeTax.Fields.CommissionExpenses),
            contributory * baseRate,
            (contributory * (rate - baseRate)) + second,
            Math.Min(remuneration * Of(quebec ? CanadaIncomeTax.Parameters.EiQuebecRate : CanadaIncomeTax.Parameters.EiRate), Of(quebec ? CanadaIncomeTax.Parameters.EiQuebecMaximum : CanadaIncomeTax.Parameters.EiMaximum)),
            quebec ? Math.Min(remuneration * Of(CanadaIncomeTax.Parameters.QpipRate), Of(CanadaIncomeTax.Parameters.QpipMaximum)) : 0m);
    }

    /// <summary>
    /// Gets a payment with this year's contributions for its credits.
    /// </summary>
    /// <param name="pay">The payment.</param>
    /// <returns>The payment.</returns>
    public CanadaPay Apply(CanadaPay pay)
        => pay.WithYearCredits(Pension, Insurance, Parental);
}

/// <summary>
/// Federal income tax by the CRA's formulas (T4127, Chapter 4, Option 1): T3 = R × A − K − K1 − K2 − K4 on the brackets
/// table, with K1 the TD1 claim (or the basic personal amount, which falls with net income) at the lowest rate, K2 the
/// credits for the pay's CPP or QPP base contribution, EI premium and QPIP premium, K4 the Canada employment amount;
/// Quebec's abatement takes its share of T3 off. A bonus is withheld on by the bonus method.
/// </summary>
public sealed class CanadaFederalWithholdingMethod : IIncomeTaxWithholdingMethod
{
    private const string BracketsTable = "Brackets";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<CanadaFederalWithholdingMethod>("Canada federal (CRA payroll deductions formulas)");

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _tables =
    [
        new(BracketsTable, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Federal brackets (R and K)")),
    ];

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _parameters =
    [
        new(CanadaIncomeTax.Parameters.BasicAmount, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Basic personal amount (BPAF), most")),
        new(CanadaIncomeTax.Parameters.BasicAmountMinimum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Basic personal amount, least")),
        new(CanadaIncomeTax.Parameters.BasicAmountReductionStart, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Net income the basic personal amount starts falling at")),
        new(CanadaIncomeTax.Parameters.BasicAmountReductionEnd, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Net income the basic personal amount stops falling at")),
        new(CanadaIncomeTax.Parameters.CanadaEmploymentAmount, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Canada employment amount (CEA)")),
        new(CanadaIncomeTax.Parameters.CppRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("CPP rate, base and first additional (fraction)")),
        new(CanadaIncomeTax.Parameters.CppBaseRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("CPP base rate (fraction)")),
        new(CanadaIncomeTax.Parameters.CppBaseMaximum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Base CPP maximum")),
        new(CanadaIncomeTax.Parameters.EiMaximum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("EI maximum premium")),
        new(CanadaIncomeTax.Parameters.QppRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("QPP rate, base and first additional (fraction)")),
        new(CanadaIncomeTax.Parameters.QppBaseRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("QPP base rate (fraction)")),
        new(CanadaIncomeTax.Parameters.QppBaseMaximum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Base QPP maximum")),
        new(CanadaIncomeTax.Parameters.EiQuebecMaximum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("EI maximum premium in Quebec")),
        new(CanadaIncomeTax.Parameters.QpipMaximum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("QPIP maximum premium")),
        new(CanadaIncomeTax.Parameters.QuebecAbatement, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Quebec abatement (fraction of basic federal tax)")),
        new(CanadaIncomeTax.Parameters.LumpSumThreshold, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Bonuses: the year's pay at or below which the flat rate applies"), Required: false),
        new(CanadaIncomeTax.Parameters.LumpSumRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("Bonuses: the flat rate (fraction)"), Required: false),
        new(CanadaIncomeTax.Parameters.PensionExemption, LocalizationSource.Create<CanadaFederalWithholdingMethod>("CPP or QPP basic exemption, for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.SecondPensionRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("CPP2 or QPP2 rate (fraction), for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.SecondPensionMaximum, LocalizationSource.Create<CanadaFederalWithholdingMethod>("CPP2 or QPP2 maximum, for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.EiRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("EI rate (fraction), for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.EiQuebecRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("EI rate in Quebec (fraction), for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.QpipRate, LocalizationSource.Create<CanadaFederalWithholdingMethod>("QPIP rate (fraction), for a year of commissions"), Required: false),
    ];

    /// <inheritdoc />
    public string Name => CanadaIncomeTax.FederalMethod;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Tables => _tables;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Parameters => _parameters;

    /// <inheritdoc />
    public bool HandlesSupplementalIncome => true;

    /// <inheritdoc />
    public bool UsesOtherTaxes => true;

    /// <inheritdoc />
    public IEnumerable<string> RequiredParameters(IncomeTaxRequest request)
        => CanadaPensionRates.Required(request);

    /// <inheritdoc />
    public async Task<decimal> CalculateAsync(IncomeTaxWithholdingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var pay = CanadaPay.From(context);
        var lowest = await context.LowestRateAsync(BracketsTable, cancellationToken);

        return await pay.TaxAsync(context, (year, annual) => YearTaxAsync(context, year, lowest, annual, cancellationToken));
    }

    // T1: basic federal tax on an annual taxable income, less the Quebec abatement.
    private static async Task<decimal> YearTaxAsync(IncomeTaxWithholdingContext context, CanadaPay pay, decimal lowest, decimal annual, CancellationToken cancellationToken)
    {
        var claim = context.AmountOrNull(CanadaIncomeTax.Fields.ClaimAmount) ?? CanadaPay.BasicAmount(context, annual + pay.PrescribedZone);
        var k1 = CanadaPay.Cents(lowest * claim);
        var k2 = CanadaPay.Cents(lowest * pay.YearBasePension) + CanadaPay.Cents(lowest * pay.YearEmploymentInsurance) + CanadaPay.Cents(lowest * pay.YearParentalInsurance);
        // K4 = lowest rate × the lesser of A and the Canada employment amount (T4127): A, the annual taxable income, so a
        // bonus paid alone still gets the credit.
        var k4 = CanadaPay.Cents(lowest * Math.Min(Math.Max(0, annual), context.Parameter(CanadaIncomeTax.Parameters.CanadaEmploymentAmount)));
        var basic = Math.Max(0, CanadaPay.Cents(await context.ComputeTableAsync(BracketsTable, Math.Max(0, annual), cancellationToken)) - k1 - k2 - k4);

        return pay.Quebec ? basic - CanadaPay.Cents(context.Parameter(CanadaIncomeTax.Parameters.QuebecAbatement) * basic) : basic;
    }
}

/// <summary>
/// Provincial and territorial income tax by the CRA's formulas (T4127, Steps 4 and 5) for the provinces it collects for:
/// T4 = V × A − KP − K1P − K2P − K4P − K5P on the brackets table, then T2 = T4 + V1 + V2 − S. Every province's own item
/// comes from the rule's parameters, so a province is set up without code: a basic personal amount that falls with net
/// income (Manitoba, Yukon), a supplemental credit (Alberta's K5P), the Canada employment amount (Yukon's K4P), a surtax
/// (Ontario's V1), a health premium table (Ontario's V2), a tax reduction for dependants (Ontario's S) or one that falls
/// with income (British Columbia's S). A bonus is withheld on by the bonus method.
/// </summary>
public sealed class CanadaProvincialWithholdingMethod : IIncomeTaxWithholdingMethod
{
    private const string BracketsTable = "Brackets";

    private const string HealthPremiumTable = "HealthPremium";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Canada provincial or territorial (CRA payroll deductions formulas)");

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _tables =
    [
        new(BracketsTable, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Provincial brackets (V and KP)")),
        new(HealthPremiumTable, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Health premium (V2), by annual taxable income; Ontario only"), Required: false),
    ];

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _parameters =
    [
        new(CanadaIncomeTax.Parameters.BasicAmount, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Basic personal amount (TCP when no TD1 was filed), most")),
        new(CanadaIncomeTax.Parameters.BasicAmountMinimum, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Basic personal amount, least (when it falls with net income)")),
        new(CanadaIncomeTax.Parameters.BasicAmountReductionStart, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Net income the basic personal amount starts falling at")),
        new(CanadaIncomeTax.Parameters.BasicAmountReductionEnd, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Net income the basic personal amount stops falling at")),
        new(CanadaIncomeTax.Parameters.CppRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("CPP rate, base and first additional (fraction)")),
        new(CanadaIncomeTax.Parameters.CppBaseRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("CPP base rate (fraction)")),
        new(CanadaIncomeTax.Parameters.CppBaseMaximum, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Base CPP maximum")),
        new(CanadaIncomeTax.Parameters.QppRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("QPP rate, for someone who worked in Quebec earlier in the year (fraction)"), Required: false),
        new(CanadaIncomeTax.Parameters.QppBaseRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("QPP base rate, for someone who worked in Quebec earlier in the year (fraction)"), Required: false),
        new(CanadaIncomeTax.Parameters.EiMaximum, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("EI maximum premium")),
        new(CanadaIncomeTax.Parameters.CanadaEmploymentAmount, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Canada employment amount for K4P (Yukon)")),
        new(CanadaIncomeTax.Parameters.SupplementalCreditThreshold, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Supplemental credit (K5P): credits it starts above (Alberta)")),
        new(CanadaIncomeTax.Parameters.SupplementalCreditRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Supplemental credit (K5P): rate (fraction)")),
        new(CanadaIncomeTax.Parameters.SurtaxThreshold1, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Surtax (V1): first threshold of basic tax (Ontario)")),
        new(CanadaIncomeTax.Parameters.SurtaxRate1, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Surtax: rate above the first threshold (fraction)")),
        new(CanadaIncomeTax.Parameters.SurtaxThreshold2, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Surtax: second threshold")),
        new(CanadaIncomeTax.Parameters.SurtaxRate2, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Surtax: rate added above the second threshold (fraction)")),
        new(CanadaIncomeTax.Parameters.DependantTaxReductionBase, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Tax reduction (S): basic amount (Ontario)")),
        new(CanadaIncomeTax.Parameters.DependantTaxReductionPerDependant, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Tax reduction: amount for each dependant")),
        new(CanadaIncomeTax.Parameters.IncomeTaxReductionAmount, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Tax reduction (S): amount (British Columbia)")),
        new(CanadaIncomeTax.Parameters.IncomeTaxReductionThreshold, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Tax reduction: income it starts falling at")),
        new(CanadaIncomeTax.Parameters.IncomeTaxReductionRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Tax reduction: how fast it falls (fraction)")),
        new(CanadaIncomeTax.Parameters.LumpSumThreshold, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Bonuses: the year's pay at or below which the flat rate applies"), Required: false),
        new(CanadaIncomeTax.Parameters.LumpSumRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("Bonuses: the flat rate (fraction)"), Required: false),
        new(CanadaIncomeTax.Parameters.PensionExemption, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("CPP or QPP basic exemption, for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.SecondPensionRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("CPP2 or QPP2 rate (fraction), for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.SecondPensionMaximum, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("CPP2 or QPP2 maximum, for a year of commissions"), Required: false),
        new(CanadaIncomeTax.Parameters.EiRate, LocalizationSource.Create<CanadaProvincialWithholdingMethod>("EI rate (fraction), for a year of commissions"), Required: false),
    ];

    /// <inheritdoc />
    public string Name => CanadaIncomeTax.ProvincialMethod;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Tables => _tables;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Parameters => _parameters;

    /// <inheritdoc />
    public bool HandlesSupplementalIncome => true;

    /// <inheritdoc />
    public bool UsesOtherTaxes => true;

    /// <inheritdoc />
    public IEnumerable<string> RequiredParameters(IncomeTaxRequest request)
        => CanadaPensionRates.Required(request);

    /// <inheritdoc />
    public async Task<decimal> CalculateAsync(IncomeTaxWithholdingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var pay = CanadaPay.From(context);
        var lowest = await context.LowestRateAsync(BracketsTable, cancellationToken);

        return await pay.TaxAsync(context, (year, annual) => YearTaxAsync(context, year, lowest, annual, cancellationToken));
    }

    // T2: provincial tax on an annual taxable income.
    private static async Task<decimal> YearTaxAsync(IncomeTaxWithholdingContext context, CanadaPay pay, decimal lowest, decimal annual, CancellationToken cancellationToken)
    {
        var parameters = context.Rule.Parameters ?? [];
        var claim = context.AmountOrNull(CanadaIncomeTax.Fields.ClaimAmount) ?? CanadaPay.BasicAmount(context, annual + pay.PrescribedZone);
        var k1 = CanadaPay.Cents(lowest * claim);
        var k2 = CanadaPay.Cents(lowest * pay.YearBasePension) + CanadaPay.Cents(lowest * pay.YearEmploymentInsurance);
        var k4 = parameters.TryGetValue(CanadaIncomeTax.Parameters.CanadaEmploymentAmount, out var employmentAmount)
            ? CanadaPay.Cents(lowest * Math.Min(Math.Max(0, annual), employmentAmount))
            : 0m;
        var k5 = parameters.TryGetValue(CanadaIncomeTax.Parameters.SupplementalCreditThreshold, out var creditThreshold)
            ? Math.Max(0, CanadaPay.Cents((k1 + k2 - creditThreshold) * context.Parameter(CanadaIncomeTax.Parameters.SupplementalCreditRate)))
            : 0m;
        var basic = Math.Max(0, CanadaPay.Cents(await context.ComputeTableAsync(BracketsTable, Math.Max(0, annual), cancellationToken)) - k1 - k2 - k4 - k5);

        // V1: a surtax on basic provincial tax.
        var surtax = parameters.TryGetValue(CanadaIncomeTax.Parameters.SurtaxThreshold1, out var surtaxThreshold)
            ? (context.Parameter(CanadaIncomeTax.Parameters.SurtaxRate1) * Math.Max(0, basic - surtaxThreshold))
                + (context.Parameter(CanadaIncomeTax.Parameters.SurtaxRate2) * Math.Max(0, basic - context.Parameter(CanadaIncomeTax.Parameters.SurtaxThreshold2, decimal.MaxValue)))
            : 0m;

        // V2: a health premium on annual taxable income.
        var premium = !string.IsNullOrEmpty(context.Rule.Tables?.GetValueOrDefault(HealthPremiumTable))
            ? await context.ComputeTableAsync(HealthPremiumTable, Math.Max(0, annual), cancellationToken)
            : 0m;

        // S: a tax reduction, for dependants or falling with income.
        var reduction = 0m;

        if (parameters.TryGetValue(CanadaIncomeTax.Parameters.DependantTaxReductionBase, out var reductionBase))
        {
            var dependants = Math.Max(0, CanadaPay.Amount(context.Election, CanadaIncomeTax.Fields.Dependants));
            var allowed = 2 * (reductionBase + (dependants * context.Parameter(CanadaIncomeTax.Parameters.DependantTaxReductionPerDependant)));

            reduction = Math.Max(0, Math.Min(basic + surtax, allowed - (basic + surtax)));
        }
        else if (parameters.TryGetValue(CanadaIncomeTax.Parameters.IncomeTaxReductionAmount, out var reductionAmount))
        {
            var threshold = context.Parameter(CanadaIncomeTax.Parameters.IncomeTaxReductionThreshold);

            reduction = Math.Min(basic, Math.Max(0, reductionAmount - (Math.Max(0, annual - threshold) * context.Parameter(CanadaIncomeTax.Parameters.IncomeTaxReductionRate))));
        }

        return Math.Max(0, basic + surtax + premium - reduction);
    }
}

/// <summary>
/// Quebec income tax by Revenu Québec's formulas (TP-1015.F, part 2.1): I = P × (G − H − CSA) − J, Y = T × I − K − the
/// TP-1015.3 claim (or the basic personal amount) at the lowest rate, with H the deduction for workers and CSA the QPP
/// enhancement deduction of periodic pay. A lump sum (bonus, retroactive pay) is withheld at the marginal rate (the second
/// method of 2.1.2), or at the flat lump sum rate when the year's income with it is at or below the threshold.
/// </summary>
public sealed class QuebecWithholdingMethod : IIncomeTaxWithholdingMethod
{
    private const string BracketsTable = "Brackets";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<QuebecWithholdingMethod>("Quebec (Revenu Québec TP-1015.F formulas)");

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _tables =
    [
        new(BracketsTable, LocalizationSource.Create<QuebecWithholdingMethod>("Quebec brackets (T and K)")),
    ];

    private static readonly IReadOnlyList<IncomeTaxWithholdingInput> _parameters =
    [
        new(CanadaIncomeTax.Parameters.BasicAmount, LocalizationSource.Create<QuebecWithholdingMethod>("Basic personal amount (E1 when no TP-1015.3 was filed)")),
        new(CanadaIncomeTax.Parameters.WorkerDeductionRate, LocalizationSource.Create<QuebecWithholdingMethod>("Deduction for workers: rate (fraction)")),
        new(CanadaIncomeTax.Parameters.WorkerDeductionMaximum, LocalizationSource.Create<QuebecWithholdingMethod>("Deduction for workers: yearly maximum")),
        new(CanadaIncomeTax.Parameters.QppRate, LocalizationSource.Create<QuebecWithholdingMethod>("QPP rate, base and first additional (fraction)")),
        new(CanadaIncomeTax.Parameters.QppBaseRate, LocalizationSource.Create<QuebecWithholdingMethod>("QPP base rate (fraction)")),
        new(CanadaIncomeTax.Parameters.LumpSumThreshold, LocalizationSource.Create<QuebecWithholdingMethod>("Lump sums: the year's income at or below which the flat rate applies")),
        new(CanadaIncomeTax.Parameters.LumpSumRate, LocalizationSource.Create<QuebecWithholdingMethod>("Lump sums: the flat rate (fraction)")),
    ];

    /// <inheritdoc />
    public string Name => CanadaIncomeTax.QuebecMethod;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Tables => _tables;

    /// <inheritdoc />
    public IReadOnlyList<IncomeTaxWithholdingInput> Parameters => _parameters;

    /// <inheritdoc />
    public bool HandlesSupplementalIncome => true;

    /// <inheritdoc />
    public bool UsesOtherTaxes => true;

    /// <inheritdoc />
    public IEnumerable<string> RequiredParameters(IncomeTaxRequest request)
        => [CanadaIncomeTax.Parameters.QppRate, CanadaIncomeTax.Parameters.QppBaseRate];

    /// <inheritdoc />
    public async Task<decimal> CalculateAsync(IncomeTaxWithholdingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;
        var periods = Math.Max(1, context.PeriodsPerYear);
        var salary = context.Income;
        var lumpSum = context.SupplementalIncome;
        var earlierLumpSums = lumpSum > 0 && request.YearSupplementalIncome.TryGetValue(IncomeTaxCategories.IncomeTax, out var earlier) ? earlier : 0m;
        var rate = context.Parameter(CanadaIncomeTax.Parameters.QppRate);
        var baseRate = context.Parameter(CanadaIncomeTax.Parameters.QppBaseRate);

        // CS = C × (0.01 ÷ 0.0630) + C2, split between periodic pay (CSA) and the lump sum (CSB) by pensionable salary.
        var enhancement = (rate > 0 ? context.OtherTax(CanadaIncomeTax.TaxCodes.Qpp) * ((rate - baseRate) / rate) : 0m) + context.OtherTax(CanadaIncomeTax.TaxCodes.Qpp2);
        var pensionable = request.Income.TryGetValue(IncomeTaxCategories.SocialInsurance, out var regularPensionable)
            ? regularPensionable + (request.SupplementalIncome.TryGetValue(IncomeTaxCategories.SocialInsurance, out var supplementalPensionable) ? supplementalPensionable : 0m)
            : salary + lumpSum;
        // The lump sum counts before a pension plan's deduction from it, as pensionable salary does.
        var pensionableLumpSum = CanadaPay.Supplemental(request, IncomeTaxCategories.SocialInsurance, lumpSum);
        var periodicEnhancement = pensionable > 0 ? enhancement * (Math.Max(0, pensionable - pensionableLumpSum) / pensionable) : enhancement;
        var lumpSumEnhancement = enhancement - periodicEnhancement;

        // A lump sum paid alone is taxed on top of a year of the person's regular salary, not on top of nothing.
        var baseSalary = salary <= 0 && lumpSum > 0 ? CanadaPay.RegularIncomePerPeriod(request) : salary;

        // H: the deduction for workers, 6% of the period's salary up to the year's maximum over the periods.
        var workerDeduction = Math.Min(context.Parameter(CanadaIncomeTax.Parameters.WorkerDeductionRate) * baseSalary, context.Parameter(CanadaIncomeTax.Parameters.WorkerDeductionMaximum) / periods);
        var deductions = context.Amount(CanadaIncomeTax.Fields.AnnualDeductions);
        var claim = Math.Round(context.AmountOrNull(CanadaIncomeTax.Fields.ClaimAmount) ?? context.Parameter(CanadaIncomeTax.Parameters.BasicAmount), 0, MidpointRounding.AwayFromZero);
        var lowest = await context.LowestRateAsync(BracketsTable, cancellationToken);
        var annual = (periods * (baseSalary - workerDeduction - periodicEnhancement)) - deductions;
        var tax = 0m;

        if (salary > 0)
        {
            tax = Math.Max(0, await context.ComputeTableAsync(BracketsTable, Math.Max(0, annual), cancellationToken) - (lowest * claim)) / periods;
        }

        if (lumpSum > 0)
        {
            if ((periods * baseSalary) + earlierLumpSums + lumpSum <= context.Parameter(CanadaIncomeTax.Parameters.LumpSumThreshold))
            {
                tax += context.Parameter(CanadaIncomeTax.Parameters.LumpSumRate) * lumpSum;
            }
            else
            {
                var withLumpSum = Math.Max(0, annual + earlierLumpSums + lumpSum - lumpSumEnhancement);
                var marginal = await context.RateAtAsync(BracketsTable, withLumpSum, cancellationToken);

                tax += marginal * Math.Max(0, lumpSum - lumpSumEnhancement);
            }
        }

        return Math.Max(0, tax);
    }
}
