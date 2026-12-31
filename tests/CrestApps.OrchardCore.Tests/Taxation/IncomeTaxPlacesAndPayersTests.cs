using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The parts of the engine states need: a home and a work state, agreements between states, work in several places, one
/// state for unemployment insurance, and contributions that go by the employer's size, its plans, a week or an hour. The
/// rules have made-up figures.
/// </summary>
public sealed class IncomeTaxPlacesAndPayersTests
{
    public static TheoryData<string, string> Agreements()
    {
        var data = new TheoryData<string, string>();

        foreach (var agreement in UnitedStatesReciprocity.All)
        {
            data.Add(agreement.Home, agreement.Work);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Agreements))]
    public async Task AnAgreementBetweenStates_CountsOnlyWithTheCertificateOnFile(string home, string work)
    {
        // Arrange
        var rules = Rules(IncomeTax(home, 4m), IncomeTax(work, 5m, IncomeTaxResidentCredit.None));
        var request = Request(home, work);

        // Act
        var without = await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        request.Elections = [new IncomeTaxElection { Jurisdiction = work, Values = new(StringComparer.Ordinal) { [IncomeTaxReciprocityOptions.CertificateFieldName] = "true" } }];

        var with = await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        // Assert: the state of the work withholds and the home state takes what is left, or only the home state withholds.
        Assert.Equal(50m, Amount(without, work));
        Assert.Equal(0m, Amount(without, home));
        Assert.Equal(1000m, Assert.Single(without.Lines, line => line.Jurisdiction == home).SubjectIncome);
        Assert.DoesNotContain(with.Lines, line => line.Jurisdiction == work);
        Assert.Equal(40m, Amount(with, home));
    }

    [Theory]
    [InlineData("US-NJ", "US-NY")]
    [InlineData("US-CT", "US-NY")]
    [InlineData("US-PA", "US-NY")]
    [InlineData("US-NY", "US-NJ")]
    [InlineData("US-NY", "US-CT")]
    [InlineData("US-NY", "US-PA")]
    [InlineData("US-CA", "US-OR")]
    public async Task WithoutAnAgreement_ACertificateChangesNothing_AndTheHomeStateTakesWhatIsLeft(string home, string work)
    {
        var request = Request(home, work);

        request.Elections = [new IncomeTaxElection { Jurisdiction = work, Values = new(StringComparer.Ordinal) { [IncomeTaxReciprocityOptions.CertificateFieldName] = "true" } }];

        var result = await Rules(IncomeTax(home, 7m), IncomeTax(work, 5m)).Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(50m, Amount(result, work));
        Assert.Equal(20m, Amount(result, home));
    }

    [Fact]
    public async Task AHomeStateThatLeavesWagesTaxedElsewhere_WithholdsOnTheRestOnly()
    {
        var rules = Rules(IncomeTax("US-PA", 3m, IncomeTaxResidentCredit.NotWithheld), IncomeTax("US-NY", 1m));
        var request = Request("US-PA", "US-NY");

        Assert.Equal(0m, Amount(await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken), "US-PA"));

        request.Places = [Place("US-NY", 0.75m), Place("US-PA", 0.25m)];

        var split = await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(7.50m, Amount(split, "US-NY"));
        Assert.Equal(7.50m, Amount(split, "US-PA"));
    }

    [Theory]
    [InlineData("US-TX", "US-OK", 0, 50)]
    [InlineData("US-OK", "US-TX", 0, 50)]
    public async Task AStateWithNoIncomeTax_LeavesOnlyTheOther(string home, string work, int texas, int oklahoma)
    {
        var result = await Rules(IncomeTax("US-OK", 5m)).Provider().CalculateAsync(Request(home, work), TestContext.Current.CancellationToken);

        Assert.Equal(texas, Amount(result, "US-TX"));
        Assert.Equal(oklahoma, Amount(result, "US-OK"));
    }

    [Fact]
    public async Task WorkInTwoStates_IsTaxedByItsPart_AndNoCentIsLost()
    {
        // 60 hours in Ohio and 20 in Oklahoma, for a person who lives in Texas.
        var request = Request("US-TX", "US-OH", 1000.01m);

        request.Places = [Place("US-OH", 0.75m), Place("US-OK", 0.25m)];

        var result = await Rules(IncomeTax("US-OH", 10m), IncomeTax("US-OK", 10m)).Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(750.01m, Assert.Single(result.Lines, line => line.Jurisdiction == "US-OH").SubjectIncome);
        Assert.Equal(250.00m, Assert.Single(result.Lines, line => line.Jurisdiction == "US-OK").SubjectIncome);
    }

    [Fact]
    public async Task UnemploymentInsurance_IsOneStates_AndWagesInAnotherUseUpTheBase()
    {
        var ohio = Contribution("US-OH", "US-OH-SUI", 2m, IncomeTaxCategories.Unemployment);
        var texas = Contribution("US-TX", "US-TX-SUI", 3m, IncomeTaxCategories.Unemployment);

        ohio.WageBase = 9000m;
        texas.WageBase = 7000m;

        // Lives in Texas, moved to Ohio's coverage after 6,000 there: 3,000 of Ohio's 9,000 are left.
        var request = Request("US-TX", "US-OH", 5000m, IncomeTaxCategories.Unemployment);

        request.UnemploymentJurisdiction = "US-OH";
        request.TaxesToDate["US-TX-SUI"] = new IncomeTaxToDate { YearTaxableIncome = 6000m, YearTax = 180m };

        var line = Assert.Single((await Rules(ohio, texas).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines);

        Assert.Equal("US-OH-SUI", line.TaxCode);
        Assert.Equal(5000m, line.SubjectIncome);
        Assert.Equal(3000m, line.TaxableIncome);
        Assert.Equal(60m, line.Amount);
    }

    [Theory]
    [InlineData(14, 0)]
    [InlineData(15, 5)]
    [InlineData(49, 5)]
    [InlineData(50, 8)]
    public async Task AContribution_GoesByTheEmployersSize(int employees, int expected)
    {
        var small = Contribution("US-ME", "US-ME-PFML", 0.5m);
        var large = Contribution("US-ME", "US-ME-PFML-ER", 0.3m);

        small.MinimumEmployees = 15;
        large.MinimumEmployees = 50;

        var request = Request("US-ME", "US-ME");

        request.PayerFacts.Employees["US-ME"] = employees;

        Assert.Equal(expected, (await Rules(small, large).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines.Sum(line => line.Amount));
    }

    [Fact]
    public async Task AContributionByTheEmployersSize_StopsThePay_WhenTheSizeIsNotKnown()
    {
        var rule = Contribution("US-ME", "US-ME-PFML", 0.5m);

        rule.MinimumEmployees = 15;

        var result = await Rules(rule).Provider().CalculateAsync(Request("US-ME", "US-ME"), TestContext.Current.CancellationToken);

        Assert.Equal(IncomeTaxProblemCodes.NoPayerValue, Assert.Single(result.Problems, problem => problem.TaxCode == rule.TaxCode).Code);
    }

    [Fact]
    public async Task APrivatePlan_OrAPersonsExemption_LeavesTheProgramOut()
    {
        var rule = Contribution("US-CT", "US-CT-PFML-EE", 0.5m);

        rule.Program = "US-CT-PFML";

        var plan = Request("US-CT", "US-CT");
        var exempt = Request("US-CT", "US-CT");

        plan.PayerFacts.PrivatePlans = ["US-CT-PFML"];
        exempt.ExemptPrograms = ["US-CT-PFML"];

        Assert.Equal(5m, Assert.Single((await Rules(rule).Provider().CalculateAsync(Request("US-CT", "US-CT"), TestContext.Current.CancellationToken)).Lines).Amount);
        Assert.Empty((await Rules(rule).Provider().CalculateAsync(plan, TestContext.Current.CancellationToken)).Lines);
        Assert.Empty((await Rules(rule).Provider().CalculateAsync(exempt, TestContext.Current.CancellationToken)).Lines);
    }

    [Fact]
    public async Task AWeeklyMaximum_IsScaledToTheRestOfThePeriod()
    {
        var rule = Contribution("US-NY", "US-NY-DBL", 0.5m);

        rule.WeeklyMaximum = 0.60m;

        // Half a month: 0.60 x 52 / 24 = 1.30, and 0.40 of it was taken by an earlier pay of the period.
        var request = Request("US-NY", "US-NY");

        request.PeriodsPerYear = 24;

        Assert.Equal(1.30m, Assert.Single((await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);

        request.TaxesToDate["US-NY-DBL"] = new IncomeTaxToDate { PeriodTax = 0.40m };

        Assert.Equal(0.90m, Assert.Single((await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);
    }

    [Fact]
    public async Task AnAmountAnHour_GoesByTheHoursOfItsPlace_AndStopsThePayWithoutThem()
    {
        var rule = Contribution("US-OR", "US-OR-WBF", null);

        rule.HourlyAmount = 0.01m;

        var request = Request("US-OR", "US-OR");

        Assert.Equal(IncomeTaxProblemCodes.NoHours, Assert.Single((await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Problems, problem => problem.TaxCode == rule.TaxCode).Code);

        request.Hours = 37.5m;
        Assert.Equal(0.375m, Assert.Single((await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);

        request.Places = [new IncomeTaxPlace { Jurisdictions = ["US", "US-OR"], Share = 0.8m, Hours = 30m }, new IncomeTaxPlace { Jurisdictions = ["US", "US-WA"], Share = 0.2m, Hours = 7.5m }];
        Assert.Equal(0.30m, Assert.Single((await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);
    }

    [Fact]
    public async Task AYearlyPaymentThreshold_TaxesTheWholePaymentThatReachesIt()
    {
        // The shipped rule: 24% once the year's payments reach the reporting amount (2,100 in 2027).
        var rules = ShippedTaxRules.Read("united-states-2027");
        var rate = rules.Rules.Single(rule => rule.TaxCode == "US-BWH").Rate.Value / 100m;

        async Task<decimal> WithholdAsync(decimal before, decimal payment, bool always = false)
        {
            var request = Request("US-TX", "US-TX", payment, IncomeTaxCategories.ContractorWithholding);

            request.PayDate = new DateOnly(2027, 6, 15);
            request.IncomeKind = IncomeKind.Contractor;
            request.ContractorWithholding = true;
            request.PaymentThresholdReached = always;
            request.RegisteredJurisdictions = ["US"];
            request.YearIncome[IncomeTaxCategories.ContractorWithholding] = before;

            return (await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines.Sum(line => line.Amount);
        }

        Assert.Equal(0m, await WithholdAsync(0m, 1500m));
        Assert.Equal(700m * rate, await WithholdAsync(1500m, 700m));
        Assert.Equal(1500m * rate, await WithholdAsync(0m, 1500m, always: true));
    }

    [Theory]
    [InlineData("2027-02-15", true)]
    [InlineData("2027-02-16", false)]
    public async Task AClaimToBeExempt_EndsOnFebruary15OfTheNextYear(string payDate, bool exempt)
    {
        var request = Request("US-TX", "US-TX", 5000m);

        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);
        request.RegisteredJurisdictions = ["US"];
        request.Elections = [new IncomeTaxElection { Jurisdiction = "US", EffectiveFrom = new DateOnly(2026, 3, 1), Values = new(StringComparer.Ordinal) { ["Exempt"] = "true" } }];

        var result = await ShippedTaxRules.Read("united-states-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(exempt, result.Lines.Where(line => line.TaxCode == "US-FIT").Sum(line => line.Amount) == 0);
        Assert.Equal(!exempt, result.Warnings.Any(warning => warning.Contains("exempt", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task PayTaxedDifferentlyInAState_UsesTheStatesFigure()
    {
        var request = Request("US-PA", "US-PA");

        request.Income["IncomeTax@US-PA"] = 1100m;

        Assert.Equal(1100m, Assert.Single((await Rules(IncomeTax("US-PA", 3m)).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).TaxableIncome);
    }

    [Fact]
    public void KentuckyAndMichigan_HaveAnAgreement_BothWays()
        => Assert.Equal(2, UnitedStatesReciprocity.All.Count(agreement => (agreement.Home, agreement.Work) is ("US-KY", "US-MI") or ("US-MI", "US-KY")));

    [Fact]
    public async Task ExtraWithholding_IsKept_WhenTheCreditTakesTheHomeStatesTax()
    {
        // Home 40, the state of the work 60: nothing is left of the home state's tax but the 30 asked for.
        var request = Request("US-NJ", "US-NY");

        request.Elections = [Extra("US-NJ", "30")];

        Assert.Equal(30m, Amount(await Rules(IncomeTax("US-NJ", 4m), IncomeTax("US-NY", 6m)).Provider().CalculateAsync(request, TestContext.Current.CancellationToken), "US-NJ"));
    }

    [Theory]
    [InlineData(false, 30)]
    [InlineData(true, 50)]
    public async Task ExtraWithholding_IsTakenFromTheRegularPay_WhenABonusWasPaidAloneBefore(bool left, int tax)
    {
        // 500 paid earlier in the period with 15 withheld: 3% of this pay's 1,000, and the 20 asked for once a period.
        var request = Request("US-PA", "US-PA");

        request.Elections = [Extra("US-PA", "20")];
        request.ExtraWithholdingLeft = left;
        request.TaxesToDate["US-PA-SIT"] = new IncomeTaxToDate { YearTaxableIncome = 500, YearTax = 15, QuarterTax = 15, PeriodTaxableIncome = 500, PeriodTax = 15 };

        Assert.Equal(tax, Amount(await Rules(IncomeTax("US-PA", 3m)).Provider().CalculateAsync(request, TestContext.Current.CancellationToken), "US-PA"));
    }

    [Fact]
    public async Task ExtraWithholding_IsNotTakenFromABonusPaidAlone_WhereTheTaxIsAFlatRate()
    {
        var request = Request("US-PA", "US-PA");

        request.Elections = [Extra("US-PA", "20")];
        request.Income = new Dictionary<string, decimal>(StringComparer.Ordinal);
        request.SupplementalIncome = new Dictionary<string, decimal>(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = 500m };
        request.RegularIncomePerPeriod[IncomeTaxCategories.IncomeTax] = 1000m;

        Assert.Equal(15m, Amount(await Rules(IncomeTax("US-PA", 3m)).Provider().CalculateAsync(request, TestContext.Current.CancellationToken), "US-PA"));
    }

    [Fact]
    public async Task AProvincesTax_IsOnAllOfThePay_WhereMostOfItWasWorked()
    {
        var request = Request("US-TX", "US-TX");

        request.RegisteredJurisdictions = ["CA", "CA-ON", "CA-QC"];
        request.HomeJurisdictions = ["CA", "CA-ON"];
        request.WorkJurisdictions = ["CA", "CA-ON"];
        request.Places = [new IncomeTaxPlace { Jurisdictions = ["CA", "CA-ON"], Share = 0.3m }, new IncomeTaxPlace { Jurisdictions = ["CA", "CA-QC"], Share = 0.7m }];

        var result = await Rules(ByPlace("CA-ON", "ONTARIO"), ByPlace("CA-QC", "QUEBEC")).Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(("QUEBEC", 100m), Assert.Single(result.Lines.Select(line => (line.TaxCode, line.Amount))));
    }

    [Fact]
    public async Task ACitysTaxByPlaceOfWork_IsOnThePartWorkedInIt()
    {
        var request = Request("US-TX", "US-OH");

        request.RegisteredJurisdictions = ["US", "US-OH", "US-OH-DAYTON", "US-OH-DUBLIN"];
        request.WorkJurisdictions = ["US", "US-OH", "US-OH-DAYTON"];
        request.Places = [new IncomeTaxPlace { Jurisdictions = ["US", "US-OH", "US-OH-DAYTON"], Share = 0.75m }, new IncomeTaxPlace { Jurisdictions = ["US", "US-OH", "US-OH-DUBLIN"], Share = 0.25m }];

        var result = await Rules(ByPlace("US-OH-DAYTON", "DAYTON"), ByPlace("US-OH-DUBLIN", "DUBLIN")).Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal([("DAYTON", 75m), ("DUBLIN", 25m)], result.Lines.Select(line => (line.TaxCode, line.Amount)).Order());
    }

    [Theory]
    [InlineData("2026-12-18", null, 12)]
    [InlineData("2026-12-18", "2026-12-31", 0)]
    [InlineData("2026-12-31", "2027-01-14", 12)]
    public async Task ATaxOnceAQuarter_IsOnTheLastPayDateOfTheSchedule(string payDate, string next, int tax)
    {
        var rule = Contribution("US-OH", "US-OH-FEE", null);
        var request = Request("US-OH", "US-OH");

        rule.QuarterlyAmount = 12m;
        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);
        request.NextPayDate = next is null ? null : DateOnly.Parse(next, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(tax, Amount(await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken), "US-OH"));
    }

    [Fact]
    public async Task ATaxOnHours_AsksForNone_WhenABonusIsPaidAlone()
    {
        var rule = Contribution("US-OR", "US-OR-WBF", null);
        var request = Request("US-OR", "US-OR");

        rule.HourlyAmount = 0.02m;

        // The other taxes of Oregon have no rule here, which is a problem of its own.
        Assert.Single((await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Problems, problem => problem.TaxCode == "US-OR-WBF");

        request.Income = new Dictionary<string, decimal>(StringComparer.Ordinal);
        request.SupplementalIncome = new Dictionary<string, decimal>(StringComparer.Ordinal) { [IncomeTaxCategories.SocialInsurance] = 500m };

        var alone = await Rules(rule).Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(alone.Problems, problem => problem.TaxCode == "US-OR-WBF");
        Assert.Equal(0m, Amount(alone, "US-OR"));
    }

    private static IncomeTaxElection Extra(string jurisdiction, string amount)
        => new() { Jurisdiction = jurisdiction, Values = new(StringComparer.Ordinal) { ["ExtraWithholding"] = amount } };

    private static IncomeTaxRule ByPlace(string jurisdiction, string code)
    {
        var rule = Contribution(jurisdiction, code, 10m);

        rule.ByPlaceOfWork = true;

        return rule;
    }

    private static ShippedTaxRules Rules(params IncomeTaxRule[] rules)
    {
        var shipped = new ShippedTaxRules();

        shipped.Rules.AddRange(rules);

        return shipped;
    }

    private static IncomeTaxRule IncomeTax(string state, decimal rate, IncomeTaxResidentCredit credit = IncomeTaxResidentCredit.Difference)
    {
        var rule = Contribution(state, state + "-SIT", rate, IncomeTaxCategories.IncomeTax);

        rule.Payer = IncomeTaxPayer.Employee;
        rule.UsesElections = true;
        rule.ResidentCredit = credit;

        return rule;
    }

    private static IncomeTaxRule Contribution(string state, string code, decimal? rate, string category = IncomeTaxCategories.SocialInsurance)
        => new()
        {
            ItemId = code,
            TaxCode = code,
            Name = code,
            Jurisdiction = state,
            Category = category,
            Payer = IncomeTaxPayer.Employer,
            Method = TaxCalculationMethodNames.Percentage,
            Rate = rate,
            Enabled = true,
            EffectiveFrom = new DateOnly(2026, 1, 1),
        };

    private static IncomeTaxPlace Place(string state, decimal share)
        => new() { Jurisdictions = ["US", state], Share = share };

    private static IncomeTaxRequest Request(string home, string work, decimal income = 1000m, string category = null)
        => new()
        {
            RegisteredJurisdictions = [home, work, .. new[] { "US-OH", "US-OK", "US-PA" }.Except([home, work])],
            HomeJurisdictions = ["US", home],
            WorkJurisdictions = ["US", work],
            PayDate = new DateOnly(2026, 6, 15),
            PeriodsPerYear = 26,
            Income = category is null
                ? new Dictionary<string, decimal>(StringComparer.Ordinal) { [IncomeTaxCategories.IncomeTax] = income, [IncomeTaxCategories.SocialInsurance] = income }
                : new Dictionary<string, decimal>(StringComparer.Ordinal) { [category] = income },
            Currency = "USD",
        };

    private static decimal Amount(IncomeTaxResult result, string jurisdiction)
        => result.Lines.Where(line => line.Jurisdiction == jurisdiction).Sum(line => line.Amount);
}
