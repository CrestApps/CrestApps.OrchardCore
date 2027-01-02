using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// A tax on income the built-in income tax provider works out: a jurisdiction's tax, at any level (country, state or
/// province, local), on the income of one tax category, paid by the earner or the payer, by one of Taxation's
/// calculation methods (a rate, a fixed amount, a table or progressive brackets) or a withholding method a country pack
/// adds, from a day on. It covers income tax withholding and the statutory contributions on earnings (such as Social
/// Security and Medicare in the United States, or the Canada Pension Plan and Employment Insurance in Canada). Any
/// jurisdiction of any country can be set up by hand; a country pack ships its own as dated recipes.
/// </summary>
public sealed class IncomeTaxRule : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets what a statement shows, such as "State income tax".
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the tax's code, the same for every dated version of the tax (year-to-date totals, wage bases and
    /// maximums sum by it), such as US-CA-SIT or CA-CPP.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction, such as US, US-CA, CA or CA-QC. One with a dash applies only to a person in it.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction whose registration covers the tax, when it isn't the rule's own: a province's tax
    /// that the federal agency collects (CA for CA-ON). <see langword="null"/> means the rule's jurisdiction. A rule
    /// applies only to a payer registered in it.
    /// </summary>
    public string CollectedBy { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a jurisdiction below a country is matched by where the person works when
    /// that is known, never by where they live (Canada's province of employment); otherwise home and work both count.
    /// </summary>
    public bool ByPlaceOfWork { get; set; }

    /// <summary>
    /// Gets or sets the jurisdictions whose people the rule doesn't apply to, such as CA-QC for the Canada Pension Plan
    /// (Quebec has its own plan). For a country's tax that isn't by place of work, these are places with a tax of their
    /// own in its stead: the pay for the work done there isn't taxed once the payer is registered there, such as US-PR
    /// for the federal income tax.
    /// </summary>
    public List<string> ExceptJurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets whose home or place of work a rule below a country applies to: anyone in its jurisdiction (the
    /// default), only a person whose home is in it, or only a person who works in it and doesn't live in it.
    /// </summary>
    public IncomeTaxResidency Residency { get; set; }

    /// <summary>
    /// Gets or sets a name the rule shares with others of which only one applies to a person, or
    /// <see langword="null"/>: of the rules of a group that apply, only the one with the lowest
    /// <see cref="GroupPriority"/> is worked out (such as a state's city taxes: a resident of a taxing city pays only
    /// its resident rate, anyone else the nonresident rate of the city they work in).
    /// </summary>
    public string ExclusiveGroup { get; set; }

    /// <summary>
    /// Gets or sets the rule's place among the rules of its <see cref="ExclusiveGroup"/>; lower wins.
    /// </summary>
    public int GroupPriority { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction whose election the rule reads, when it isn't the rule's own, or
    /// <see langword="null"/>: a city tax that takes the exemptions of the state's withholding certificate (US-MI for
    /// US-MI-DETROIT).
    /// </summary>
    public string ElectionsFrom { get; set; }

    /// <summary>
    /// Gets or sets the tax category whose income is taxed.
    /// </summary>
    public string Category { get; set; } = IncomeTaxCategories.IncomeTax;

    /// <summary>
    /// Gets or sets the kinds of income the rule applies to. Empty means employment income, or a contractor's payments
    /// for a rule of the <see cref="IncomeTaxCategories.ContractorWithholding"/> category.
    /// </summary>
    public List<IncomeKind> IncomeKinds { get; set; } = [];

    /// <summary>
    /// Gets or sets who pays.
    /// </summary>
    public IncomeTaxPayer Payer { get; set; }

    /// <summary>
    /// Gets or sets the kind of rule, chosen when it is added and fixed afterwards: one of
    /// <see cref="IncomeTaxRuleSources"/> or a source a country pack registers (<c>IncomeTaxRuleSourceOptions</c>),
    /// such as UnitedStatesFormW4. It decides which fields the rule's editor shows; the calculation reads only
    /// <see cref="Method"/> and the amounts. A rule saved without one gets <see cref="IncomeTaxRuleSources.Infer"/>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the name of Taxation's calculation method, such as Percentage or Progressive, or of a withholding
    /// method a country pack adds (<c>IIncomeTaxWithholdingMethod</c>), such as UnitedStatesFormW4.
    /// </summary>
    public string Method { get; set; } = "Percentage";

    /// <summary>
    /// Gets or sets the rate, as a percent (6.2 for 6.2%), for a method that takes a rate.
    /// </summary>
    public decimal? Rate { get; set; }

    /// <summary>
    /// Gets or sets the kind of value each payer has for this tax, one of <see cref="IncomeTaxPayerValueKinds"/>, or
    /// <see langword="null"/> when the rule's own amounts always apply. With <see cref="IncomeTaxPayerValueKinds.Rate"/>
    /// the payer's rate on the pay date replaces <see cref="Rate"/> (an unemployment insurance rate); with
    /// <see cref="IncomeTaxPayerValueKinds.Multiplier"/> the payer's multiplier replaces <see cref="ShareMultiplier"/>
    /// (a reduced Employment Insurance employer rate). The request carries the payer's values by <see cref="TaxCode"/>,
    /// and the rule's own amount applies to a payer without one.
    /// </summary>
    public string PayerValue { get; set; }

    /// <summary>
    /// Gets or sets the value the agency gives a new payer, such as a new employer's unemployment insurance rate, or
    /// <see langword="null"/>. It is only shown where payers' values are entered; nothing is ever worked out with it.
    /// </summary>
    public decimal? NewPayerValue { get; set; }

    /// <summary>
    /// Gets or sets whether the payer's own rate replaces <see cref="Rate"/>. Kept so rules saved, exported or written in
    /// recipes before <see cref="PayerValue"/> still read: <see langword="true"/> sets <see cref="PayerValue"/> to
    /// <see cref="IncomeTaxPayerValueKinds.Rate"/>. It always reads <see langword="false"/> and is never written.
    /// </summary>
    [Obsolete("Use PayerValue with IncomeTaxPayerValueKinds.Rate.")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RateFromRegistration
    {
        get => false;
        set
        {
            if (value && string.IsNullOrEmpty(PayerValue))
            {
                PayerValue = IncomeTaxPayerValueKinds.Rate;
            }
        }
    }

    /// <summary>
    /// Gets or sets the fixed amount, for a method that takes one.
    /// </summary>
    public decimal? FixedAmount { get; set; }

    /// <summary>
    /// Gets or sets the Taxation tax table, for a method that takes a table (rates in its rows are fractions).
    /// </summary>
    public string TaxTableId { get; set; }

    /// <summary>
    /// Gets or sets the income taxed in a calendar year at most, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? WageBase { get; set; }

    /// <summary>
    /// Gets or sets the income of a calendar year above which the tax starts, or <see langword="null"/>: only the
    /// part of the year's income over it is taxed, such as an additional rate on high earners or a second tier of a
    /// pension plan above the first ceiling.
    /// </summary>
    public decimal? WageThreshold { get; set; }

    /// <summary>
    /// Gets or sets an amount of a year's income that is never taxed, taken off each pay in proportion to the pay
    /// periods of a year, such as the basic exemption of a pension plan; or <see langword="null"/>.
    /// </summary>
    public decimal? YearlyExemption { get; set; }

    /// <summary>
    /// Gets or sets the most tax taken in a calendar year, such as a contribution's maximum; or
    /// <see langword="null"/> for no limit.
    /// </summary>
    public decimal? YearlyMaximum { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the tax is owed only for some months of a year (a pension plan a person joins
    /// at 18 and may stop paying): <see cref="YearlyMaximum"/> and <see cref="WageThreshold"/> are then that part of the
    /// year's, and nothing is taken outside those months. The months come from the <c>ContributionsFrom</c> and
    /// <c>ContributionsTo</c> dates of the election of <see cref="ElectionsFrom"/> (or of the rule's own jurisdiction); all
    /// twelve without them.
    /// </summary>
    public bool ProratedByMonths { get; set; }

    /// <summary>
    /// Gets or sets the codes of taxes that count toward <see cref="YearlyMaximum"/> too, each at this rule's rate, because
    /// the same earnings can't be taxed twice (Quebec's pension plan and the Canada Pension Plan, for a person who moves
    /// between Quebec and another province in the year).
    /// </summary>
    public List<string> MaximumSharedWith { get; set; } = [];

    /// <summary>
    /// Gets or sets the codes of the taxes whose income to date is the year's income a <see cref="WageThreshold"/> counts
    /// for a person who owes the tax for only some months (<see cref="ProratedByMonths"/>): pay from before those months
    /// isn't part of it.
    /// </summary>
    public List<string> ThresholdIncomeOf { get; set; } = [];

    /// <summary>
    /// Gets or sets the code of another tax of the same pay this rule is a share of, such as the employer's share of a
    /// contribution; the rule's amount is then <see cref="ShareMultiplier"/> times that tax's amount, within
    /// <see cref="YearlyMaximum"/>.
    /// </summary>
    public string ShareOfTaxCode { get; set; }

    /// <summary>
    /// Gets or sets how many times the tax named by <see cref="ShareOfTaxCode"/> this rule takes, such as 1.4.
    /// </summary>
    public decimal? ShareMultiplier { get; set; }

    /// <summary>
    /// Gets or sets the tax tables of a withholding method, by the method's key (such as Single or
    /// MarriedFilingJointly), each a Taxation tax table id.
    /// </summary>
    public Dictionary<string, string> Tables { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the amounts of a withholding method, by the method's key, such as a year's indexed basic amount.
    /// </summary>
    public Dictionary<string, decimal> Parameters { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a value indicating whether the income of the period is turned into a year's income before the
    /// method is applied, and the result back into a period's tax (how income tax tables are written).
    /// </summary>
    public bool Annualize { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person's election for the jurisdiction applies: exempt withholds
    /// nothing, each allowance lowers a year's income by <see cref="AllowanceAmount"/>, and extra withholding is added.
    /// </summary>
    public bool UsesElections { get; set; }

    /// <summary>
    /// Gets or sets what one allowance lowers a year's income by.
    /// </summary>
    public decimal? AllowanceAmount { get; set; }

    /// <summary>
    /// Gets or sets what each exemption a person claims lowers a year's income by, for a flat rate rule, or
    /// <see langword="null"/>: the exemptions are the <c>Exemptions</c> of the election of <see cref="ElectionsFrom"/>
    /// (or of the rule's own jurisdiction), none when that election is exempt, and the tax is the rate on the year's
    /// income less the exemptions, never below zero, for one period (a city tax with a yearly exemption).
    /// </summary>
    public decimal? ExemptionAllowance { get; set; }

    /// <summary>
    /// Gets or sets the codes of other taxes of the same payment, paid by the earner, that a withholding method deducts
    /// from the income it withholds on, such as Social Security and Medicare for a state that deducts them up to a
    /// yearly limit.
    /// </summary>
    public List<string> DeductedTaxCodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the codes of other taxes of the same payment, paid by the earner, that a withholding method takes off
    /// its own tax, such as the wage and salary tax of the Northern Mariana Islands off their income tax.
    /// </summary>
    public List<string> CreditedTaxCodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the flat rate, as a percent, of supplemental income withheld with the flat method, or
    /// <see langword="null"/> to withhold it with regular income.
    /// </summary>
    public decimal? SupplementalRate { get; set; }

    /// <summary>
    /// Gets or sets the rate, as a percent, of the supplemental income a person is paid in a calendar year above
    /// <see cref="SupplementalExcessThreshold"/>, withheld whatever the method and the election, or
    /// <see langword="null"/>.
    /// </summary>
    public decimal? SupplementalExcessRate { get; set; }

    /// <summary>
    /// Gets or sets the supplemental income of a calendar year above which <see cref="SupplementalExcessRate"/> applies.
    /// </summary>
    public decimal? SupplementalExcessThreshold { get; set; }

    /// <summary>
    /// Gets or sets the flat rates, as percents, of kinds of supplemental income that have their own (such as 10.23 for
    /// California's bonuses and stock options), by the kind of the pay code; other kinds take <see cref="SupplementalRate"/>.
    /// </summary>
    public Dictionary<string, decimal> SupplementalRates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets how supplemental income paid apart from regular pay is withheld on when no flat rate is used.
    /// </summary>
    public IncomeTaxSupplementalBasis SupplementalBasis { get; set; }

    /// <summary>
    /// Gets or sets the income of a calendar year from which a payment is taxed, or <see langword="null"/>: nothing is
    /// taken while the year's income, this payment included, is under it, and the whole payment that reaches it is taxed
    /// (backup withholding). Unlike <see cref="WageThreshold"/>, not only the part over it.
    /// </summary>
    public decimal? PaymentThreshold { get; set; }

    /// <summary>
    /// Gets or sets the most tax taken for a week, as New York's and Hawaii's disability contributions limit it, or
    /// <see langword="null"/>. A pay takes as many weeks as its period has.
    /// </summary>
    public decimal? WeeklyMaximum { get; set; }

    /// <summary>
    /// Gets or sets the amount for each hour worked, for a tax on hours (Oregon's workers' benefit fund, Washington's
    /// workers' compensation), or <see langword="null"/>.
    /// </summary>
    public decimal? HourlyAmount { get; set; }

    /// <summary>
    /// Gets or sets an amount taken once a calendar quarter, on the last pay of the quarter (New Mexico's workers'
    /// compensation fee), or <see langword="null"/>.
    /// </summary>
    public decimal? QuarterlyAmount { get; set; }

    /// <summary>
    /// Gets or sets an amount for each week of work, such as a city's service fee, or <see langword="null"/>. A pay takes
    /// as many weeks as its period has, once however many payments the period has.
    /// </summary>
    public decimal? WeeklyAmount { get; set; }

    /// <summary>
    /// Gets or sets an amount taken once a calendar month, such as a city's occupational tax, on the first pay of the
    /// month that brings the month's pay to <see cref="MonthlyThreshold"/>.
    /// </summary>
    public decimal? MonthlyAmount { get; set; }

    /// <summary>
    /// Gets or sets the pay of a calendar month from which <see cref="MonthlyAmount"/> is owed, or <see langword="null"/>
    /// when any pay owes it.
    /// </summary>
    public decimal? MonthlyThreshold { get; set; }

    /// <summary>
    /// Gets or sets what the state a person lives in does when the state they work in withholds from the same wages. On a
    /// city's rule, it is about the other cities of the same state.
    /// </summary>
    public IncomeTaxResidentCredit ResidentCredit { get; set; }

    /// <summary>
    /// Gets or sets the most of this tax, as a percent of it, that <see cref="IncomeTaxResidentCredit.Difference"/> takes
    /// off for the tax of the place of work, or <see langword="null"/> for all of it. A Michigan city gives its residents
    /// credit for another city's tax up to its own rate for nonresidents, which is half of the residents' rate (50).
    /// </summary>
    public decimal? ResidentCreditMaximumShare { get; set; }

    /// <summary>
    /// Gets or sets the fewest people the payer employs for the rule to apply, or <see langword="null"/> for any number.
    /// </summary>
    public int? MinimumEmployees { get; set; }

    /// <summary>
    /// Gets or sets the most people the payer employs for the rule to apply, or <see langword="null"/> for any number.
    /// </summary>
    public int? MaximumEmployees { get; set; }

    /// <summary>
    /// Gets or sets the name of the program an approved private plan of the payer replaces (such as <c>US-CO-FAMLI</c>):
    /// the rule doesn't apply while the payer has one. <see langword="null"/> when no plan replaces it.
    /// </summary>
    public string Program { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the figures come from, in the source register that ships with the
    /// rules, or <see langword="null"/>.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets where in the document the figures are, such as <c>p. 6</c>.
    /// </summary>
    public string SourcePage { get; set; }

    /// <summary>
    /// Gets or sets how far the shipped figures were compared with official publications. A change made on the site takes
    /// it back to <see cref="IncomeTaxEvidence.None"/>.
    /// </summary>
    public IncomeTaxEvidence Evidence { get; set; }

    /// <summary>
    /// Gets or sets the first day the rule applies (by pay date).
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day the rule applies, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the tax itself ends with the rule: it was repealed, or a tax with another
    /// code replaces it. Otherwise a rule that ended with no later version is a tax that may still be owed, and a payment
    /// after it has an <c>IncomeTaxProblem</c>.
    /// </summary>
    public bool EndsForGood { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule is in use.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets who last checked the rule's figures against the agency's publications, or <see langword="null"/>
    /// when nobody has since it last changed. It only informs: an unchecked rule is still worked out.
    /// </summary>
    public string VerifiedBy { get; set; }

    /// <summary>
    /// Gets or sets when the rule was checked, or <see langword="null"/>. Any change to the rule clears it.
    /// </summary>
    public DateTime? VerifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets what the rule was checked against, such as "Michigan Form 446 (2026)", or <see langword="null"/>.
    /// </summary>
    public string VerificationSource { get; set; }

    /// <summary>
    /// Gets a value indicating whether someone checked the rule since it last changed.
    /// </summary>
    [JsonIgnore]
    public bool IsVerified
        => VerifiedUtc is not null;

    /// <summary>
    /// Gets or sets when it was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets a copy of the rule with another rate, for one calculation.
    /// </summary>
    /// <param name="rate">The rate, as a percent.</param>
    /// <returns>The copy.</returns>
    public IncomeTaxRule WithRate(decimal rate)
    {
        var copy = (IncomeTaxRule)MemberwiseClone();

        copy.Rate = rate;

        return copy;
    }

    /// <summary>
    /// Gets a copy of the rule with the payer's own value in place of the amount <see cref="PayerValue"/> names, for one
    /// calculation: the rate of a rate rule, the amount for an hour or the multiplier of a share of another tax. The part
    /// of an employee's tax the payer pays itself changes no amount of the rule.
    /// </summary>
    /// <param name="value">The payer's value.</param>
    /// <returns>The copy, or the rule itself when it takes no payer value.</returns>
    public IncomeTaxRule WithPayerValue(decimal value)
    {
        var kind = IncomeTaxPayerValueKinds.Find(PayerValue);

        if (kind is null or IncomeTaxPayerValueKinds.PaidShare)
        {
            return this;
        }

        var copy = (IncomeTaxRule)MemberwiseClone();

        if (kind == IncomeTaxPayerValueKinds.Rate)
        {
            copy.Rate = value;
        }
        else if (kind == IncomeTaxPayerValueKinds.HourlyAmount)
        {
            copy.HourlyAmount = value;
        }
        else
        {
            copy.ShareMultiplier = value;
        }

        return copy;
    }

    /// <summary>
    /// Gets whether the rule applies on a pay date.
    /// </summary>
    /// <param name="payDate">The pay date.</param>
    /// <returns><see langword="true"/> when it applies.</returns>
    public bool AppliesOn(DateOnly payDate)
        => Enabled && EffectiveFrom <= payDate && (EffectiveTo is null || EffectiveTo >= payDate);

    /// <summary>
    /// Gets whether the rule applies to a kind of income.
    /// </summary>
    /// <param name="kind">The kind of income.</param>
    /// <returns><see langword="true"/> when it applies.</returns>
    public bool AppliesTo(IncomeKind kind)
        => IncomeKinds is { Count: > 0 } kinds
            ? kinds.Contains(kind)
            : kind == (Category == IncomeTaxCategories.ContractorWithholding ? IncomeKind.Contractor : IncomeKind.Employment);
}
