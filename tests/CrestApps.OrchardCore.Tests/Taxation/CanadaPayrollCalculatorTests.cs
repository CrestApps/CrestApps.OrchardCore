using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The shipped Canadian rules against the results of the CRA's own Payroll Deductions Online Calculator (PDOC), saved in
/// <c>tests/fixtures/tax/CA</c> with the version and the day they were read. Each case is one run of the calculator; the
/// few where the rules follow the published formulas and the calculator gives another amount are named here with why.
/// </summary>
public sealed class CanadaPayrollCalculatorTests
{
    // Where the calculator's amount isn't the published formula's, by case and tax.
    private static readonly Dictionary<string, string> _differences = new(StringComparer.Ordinal)
    {
        // Regular pay under the period's basic exemption: the calculator takes no CPP or QPP from the bonus either. The
        // published formula takes it from what the two together have above the exemption.
        ["on-small-bonus:CA-CPP"] = "Regular pay under the exemption",
        ["on-small-bonus-over:CA-CPP"] = "Regular pay under the exemption",
        ["on-small-5000:CA-CPP"] = "Regular pay under the exemption",
        ["on-small-b1:CA-CPP"] = "Regular pay under the exemption",
        ["qc-small-bonus:CA-QC-QPP"] = "Regular pay under the exemption",

        // Paid when a sale is made: the calculator's exemption is for the days since the last payment; a pay run's is for
        // its pay period.
        ["com-on-days:CA-CPP"] = "Exemption by days",
        ["com-bc:CA-CPP"] = "Exemption by days",
        ["com-on-high:CA-CPP"] = "Exemption by days",
        ["com-qc-days:CA-QC-QPP"] = "Exemption by days",

        // One cent: the calculator seems to round the base share of the contribution (0.0475 ÷ 0.0575), which T4127 doesn't.
        ["on-bonus:CA-ON-PIT"] = "One cent of rounding",
        ["on-bonus-rrsp:CA-ON-PIT"] = "One cent of rounding",
        ["qc-bonus-rrsp:CA-FIT"] = "One cent of rounding",
    };

    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);

    public static TheoryData<int, string> Cases
    {
        get
        {
            var data = new TheoryData<int, string>();

            foreach (var year in new[] { 2026, 2027 })
            {
                foreach (var calculation in Read(year))
                {
                    data.Add(year, calculation.Name);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ThePay_IsWhatTheCalculatorGives(int year, string name)
    {
        var calculation = Read(year).Single(candidate => candidate.Name == name);
        var result = await ShippedTaxRules.Read($"canada-{year}").Provider().CalculateAsync(calculation.Request(), TestContext.Current.CancellationToken);

        Assert.Empty(result.Warnings);
        Assert.Empty(result.Problems);

        var amounts = result.Lines.ToLookup(line => line.TaxCode, line => Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero), StringComparer.Ordinal);
        var wrong = calculation.Expected
            .Select(pair => (Code: pair.Key, Expected: pair.Value, Actual: amounts[pair.Key].Sum()))
            .Where(pair => pair.Expected != pair.Actual && !_differences.ContainsKey(name + ":" + pair.Code))
            .Select(pair => $"{pair.Code}: {pair.Actual} instead of {pair.Expected}");

        Assert.True(!wrong.Any(), string.Join("; ", wrong));

        // A difference that went away is no difference: its entry has to go.
        Assert.DoesNotContain(calculation.Expected, pair => _differences.ContainsKey(name + ":" + pair.Key) && pair.Value == amounts[pair.Key].Sum());
    }

    // T4127, 124th edition: BPAF = 16,879 − (NI − 186,157) × (1,665 ÷ 79,046) and BPAMB = 15,780 − (NI − 200,000) ×
    // (15,780 ÷ 200,000), with NI = A = 26 × (9,000 − F5) = 231,695.10. The calculator doesn't lower the amount itself, so
    // the expected tax is its tax plus the credit lost, at the lowest rate, over the periods.
    [Theory]
    [InlineData("on-falling-basic", "184638", "116880")]
    [InlineData("yt-falling-basic", "184638", "80241")]
    [InlineData("mb-falling-basic", "184638", "126203")]
    public async Task WithNoClaimFiled_TheBasicAmountFallsWithIncome(string name, string federal, string provincial)
    {
        var calculation = Read(2027).Single(candidate => candidate.Name == name);

        calculation.Claims.Clear();

        var result = await ShippedTaxRules.Read("canada-2027").Provider().CalculateAsync(calculation.Request(), TestContext.Current.CancellationToken);

        decimal Cents(string code)
            => Math.Round(result.Lines.Where(line => line.TaxCode == code).Sum(line => line.Amount) * 100, 0, MidpointRounding.AwayFromZero);

        Assert.Equal(decimal.Parse(federal, CultureInfo.InvariantCulture), Cents(CanadaIncomeTax.TaxCodes.FederalIncomeTax));
        Assert.Equal(decimal.Parse(provincial, CultureInfo.InvariantCulture), Cents(calculation.Province + "-PIT"));
    }

    private static List<Calculation> Read(int year)
        => JsonSerializer.Deserialize<Calculations>(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "CA", year.ToString(CultureInfo.InvariantCulture), "pdoc.json")), _options).Cases;

    private sealed class Calculations
    {
        public List<Calculation> Cases { get; set; } = [];
    }

    internal sealed class CommissionYear
    {
        public decimal Remuneration { get; set; }

        public decimal Expenses { get; set; }

        public int? Days { get; set; }
    }

    internal sealed class Calculation
    {
        public string Name { get; set; }

        public string Province { get; set; }

        public string PayDate { get; set; }

        public int Periods { get; set; }

        public decimal Income { get; set; }

        public decimal Bonus { get; set; }

        public decimal EarlierBonuses { get; set; }

        /// <summary>Contributions to a pension plan taken from the income, which lower tax only.</summary>
        public decimal Deductions { get; set; }

        /// <summary>Contributions to a pension plan taken from the bonus.</summary>
        public decimal BonusDeductions { get; set; }

        /// <summary>
        /// The claim amounts the calculator was given, for a person whose income is high enough for the basic amount to
        /// fall: it keeps the amount entered.
        /// </summary>
        public Dictionary<string, decimal> Claims { get; set; } = [];

        public CommissionYear Commission { get; set; }

        public int? PensionableMonths { get; set; }

        public bool PensionExempt { get; set; }

        public bool InsuranceExempt { get; set; }

        public bool MaximumsReached { get; set; }

        public Dictionary<string, decimal> TaxesToDate { get; set; } = [];

        public decimal PensionableToDate { get; set; }

        public decimal InsurableToDate { get; set; }

        public Dictionary<string, decimal> Expected { get; set; } = [];

        public IncomeTaxRequest Request()
        {
            var date = DateOnly.ParseExact(PayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var quebec = Province == CanadaIncomeTax.Quebec;
            var election = new IncomeTaxElection { Jurisdiction = CanadaIncomeTax.Jurisdiction };
            var request = new IncomeTaxRequest
            {
                RegisteredJurisdictions = [CanadaIncomeTax.Jurisdiction, CanadaIncomeTax.Quebec],
                WorkJurisdictions = [Province],
                HomeJurisdictions = [Province],
                PayDate = date,
                PeriodsPerYear = Periods,
                Currency = "CAD",
                Elections = [election],
            };

            foreach (var category in new[] { IncomeTaxCategories.IncomeTax, IncomeTaxCategories.SocialInsurance, CanadaIncomeTax.Categories.InsurableEarnings })
            {
                request.Income[category] = Income;
                request.SupplementalIncome[category] = Bonus;
            }

            request.Income[IncomeTaxCategories.IncomeTax] -= Deductions;
            request.SupplementalIncome[IncomeTaxCategories.IncomeTax] -= BonusDeductions;

            foreach (var (jurisdiction, claim) in Claims)
            {
                var claimed = election;

                if (jurisdiction != CanadaIncomeTax.Jurisdiction)
                {
                    claimed = new IncomeTaxElection { Jurisdiction = jurisdiction };
                    request.Elections.Add(claimed);
                }

                claimed.Values[CanadaIncomeTax.Fields.ClaimAmount] = claim.ToString(CultureInfo.InvariantCulture);
            }

            request.YearSupplementalIncome[IncomeTaxCategories.IncomeTax] = EarlierBonuses;
            request.YearIncome[IncomeTaxCategories.SocialInsurance] = PensionableToDate;

            foreach (var (code, tax) in TaxesToDate)
            {
                request.TaxesToDate[code] = new IncomeTaxToDate { YearTax = tax };
            }

            // The pensionable earnings of the year are those of the plan the person contributes to.
            var plan = quebec ? CanadaIncomeTax.TaxCodes.Qpp : CanadaIncomeTax.TaxCodes.Cpp;

            request.TaxesToDate[plan] = new IncomeTaxToDate { YearTax = request.ToDate(plan).YearTax, YearTaxableIncome = PensionableToDate };

            if (Commission is { } commission)
            {
                election.Values[CanadaIncomeTax.Fields.CommissionRemuneration] = commission.Remuneration.ToString(CultureInfo.InvariantCulture);
                election.Values[CanadaIncomeTax.Fields.CommissionExpenses] = commission.Expenses.ToString(CultureInfo.InvariantCulture);
            }

            if (PensionableMonths is { } months)
            {
                // The months at the start of the year for a pay in them, else those at its end.
                var last = date.Month <= months;

                election.Values[last ? CanadaIncomeTax.Fields.ContributionsTo : CanadaIncomeTax.Fields.ContributionsFrom] = new DateOnly(date.Year, last ? months : 13 - months, 15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            if (PensionExempt)
            {
                election.Values[CanadaIncomeTax.Fields.ContributionsTo] = new DateOnly(date.Year - 1, 12, 31).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            if (InsuranceExempt)
            {
                request.Income[CanadaIncomeTax.Categories.InsurableEarnings] = 0m;
                request.SupplementalIncome[CanadaIncomeTax.Categories.InsurableEarnings] = 0m;
            }

            if (MaximumsReached)
            {
                foreach (var code in new[] { plan, quebec ? CanadaIncomeTax.TaxCodes.Qpp2 : CanadaIncomeTax.TaxCodes.Cpp2, quebec ? CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec : CanadaIncomeTax.TaxCodes.EmploymentInsurance })
                {
                    request.TaxesToDate[code] = new IncomeTaxToDate { YearTax = 100_000m };
                }
            }

            return request;
        }
    }
}
