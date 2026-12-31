using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The local taxes that go by a code on the person's certificate: Indiana's counties, Ohio's school districts and
/// Pennsylvania's political subdivisions, and the amounts taken once a month.
/// </summary>
public sealed class StateLocalTaxTests
{
    private const decimal Pay = 2000m;

    [Fact]
    public async Task IndianasCounty_IsWithheldAtTheRateOfTheCode_AfterTheExemptions()
    {
        var rules = ShippedTaxRules.Read("us-in-2027");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-IN-CIT");
        var line = Assert.Single((await CalculateAsync(rules, "US-IN", ("LocalCode", "02"), ("Exemptions", "2"))).Lines, candidate => candidate.TaxCode == rule.TaxCode);
        var taxable = Pay - (2 * rule.Parameters["Allowance:Exemptions"] / 26m);

        Assert.Equal(Math.Round(taxable * rule.Parameters["LocalRate.02"] / 100m, 2, MidpointRounding.AwayFromZero), Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero));
        Assert.Equal("02", line.LocalCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("99")]
    public async Task IndianasCounty_WithoutACodeItKnows_StopsThePay(string code)
    {
        var result = await CalculateAsync(ShippedTaxRules.Read("us-in-2027"), "US-IN", ("LocalCode", code));

        Assert.Equal(IncomeTaxProblemCodes.NoLocalCode, Assert.Single(result.Problems, problem => problem.TaxCode == "US-IN-CIT").Code);
    }

    [Fact]
    public async Task IndianasCounty_IsWithheldFromSomeoneOfAStateWithAnAgreement()
    {
        // Lives in Ohio with a certificate on file: no Indiana income tax, and the tax of the county of work.
        var result = await CalculateAsync(ShippedTaxRules.Read("us-in-2027"), "US-IN", home: "US-OH", ("LocalCode", "02"), (IncomeTaxReciprocityOptions.CertificateFieldName, "true"));

        Assert.DoesNotContain(result.Lines, line => line.TaxCode == "US-IN-SIT");
        Assert.Single(result.Lines, line => line.TaxCode == "US-IN-CIT");
    }

    [Theory]
    [InlineData("LocalRate.")]
    [InlineData("LocalWageRate.")]
    public async Task AnOhioSchoolDistrict_TaxesItsOwnBase(string kind)
    {
        var rules = ShippedTaxRules.Read("us-oh-2027");
        var rule = rules.Rules.Single(candidate => candidate.TaxCode == "US-OH-SDIT");
        var (key, rate) = rule.Parameters.First(parameter => parameter.Key.StartsWith(kind, StringComparison.Ordinal));
        var line = Assert.Single((await CalculateAsync(rules, "US-OH", ("LocalCode", key[kind.Length..]), ("Allowances", "3"))).Lines, candidate => candidate.TaxCode == rule.TaxCode);

        // An earned income district taxes the whole wage; the other kind takes the state's exemptions off first.
        var taxable = kind == "LocalRate." ? Pay - (3 * rule.Parameters["Allowance"] / 26m) : Pay;

        Assert.Equal(Math.Round(taxable * rate / 100m, 2, MidpointRounding.AwayFromZero), Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public async Task AnOhioSchoolDistrictWithoutATax_IsNotAProblem_AndAnUnknownNumberSaysSo()
    {
        var rules = ShippedTaxRules.Read("us-oh-2027");
        var none = await CalculateAsync(rules, "US-OH");
        var unknown = await CalculateAsync(rules, "US-OH", ("LocalCode", "2503"));

        Assert.DoesNotContain(none.Problems.Concat(unknown.Problems), problem => problem.TaxCode == "US-OH-SDIT");
        Assert.DoesNotContain(none.Warnings, warning => warning.Contains("local code", StringComparison.Ordinal));
        Assert.Contains(unknown.Warnings, warning => warning.Contains("2503", StringComparison.Ordinal));
        Assert.Equal(0m, unknown.Lines.Where(line => line.TaxCode == "US-OH-SDIT").Sum(line => line.Amount));
    }

    [Theory]
    [InlineData(1.6, 1.0, 1.6, "HOME")]
    [InlineData(0.5, 1.0, 1.0, "WORK")]
    [InlineData(1.0, 1.0, 1.0, "HOME")]
    public async Task TheHigherOfTheHomesAndTheWorkplacesRates_IsWithheld(decimal home, decimal work, decimal expected, string code)
    {
        var rules = Local(new Dictionary<string, decimal> { ["LocalRate.HOME"] = home, ["WorkLocalRate.WORK"] = work, ["LocalCodeRequired"] = 1m }, "UnitedStatesStateFormula");
        var line = Assert.Single((await CalculateAsync(rules, "US-PA", ("LocalCode", "HOME"), ("WorkLocalCode", "WORK"))).Lines);

        Assert.Equal(Pay * expected / 100m, line.Amount, 2);
        Assert.Equal(code, line.LocalCode);
    }

    [Theory]
    [InlineData("540705", "700102")]
    [InlineData("700102", "540705")]
    [InlineData("880000", "700102")]
    [InlineData("700102", "880000")]
    public async Task PennsylvaniasEarnedIncomeTax_IsTheHigherOfTheRegistersTwoRates(string home, string work)
    {
        var line = Assert.Single((await CalculateAsync(ShippedTaxRules.Read("us-pa-2027"), "US-PA", ("LocalCode", home), ("WorkLocalCode", work))).Lines, candidate => candidate.TaxCode == "US-PA-EIT");
        var expected = Math.Max(Register("2027/local-register-january.csv", home, "residentRate"), Register("2027/local-register-january.csv", work, "nonresidentRate"));

        Assert.True(expected > 0m);
        Assert.Equal(Pay * expected, line.Amount, 2);
    }

    [Fact]
    public async Task PennsylvaniasLocalServicesTax_IsSpreadOverTheYear_AndNotTakenWithTheCertificate()
    {
        var rules = ShippedTaxRules.Read("us-pa-2027");
        var yearly = Register("2027/local-register-january.csv", "700102", "totalLst");
        var line = Assert.Single((await CalculateAsync(rules, "US-PA", ("LocalCode", "700102"), ("WorkLocalCode", "700102"))).Lines, candidate => candidate.TaxCode == "US-PA-LST");
        var exempt = await CalculateAsync(rules, "US-PA", ("LocalCode", "700102"), ("WorkLocalCode", "700102"), ("Exempt:US-PA-LST", "true"));

        Assert.Equal(yearly / 26m, line.Amount);
        Assert.DoesNotContain(exempt.Lines, candidate => candidate.TaxCode == "US-PA-LST" && candidate.Amount != 0m);
        Assert.Single(exempt.Lines, candidate => candidate.TaxCode == "US-PA-EIT");
    }

    [Theory]
    [InlineData("2026-06-30", true, 74.80)]
    [InlineData("2026-07-01", true, 74.70)]
    [InlineData("2026-06-30", false, 68.60)]
    [InlineData("2026-07-01", false, 68.50)]
    public async Task PhiladelphiasTax_ChangesOnTheFirstOfJuly_AndReplacesTheOtherLocalTaxes(string payDate, bool resident, decimal expected)
    {
        var request = Request("US-PA", null);

        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);
        request.WorkJurisdictions = ["US", "US-PA", "US-PA-PHILADELPHIA"];
        request.HomeJurisdictions = resident ? ["US", "US-PA", "US-PA-PHILADELPHIA"] : ["US", "US-PA", "US-PA-ABINGTON"];

        var result = await ShippedTaxRules.Read("us-pa-2026").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);
        var local = Assert.Single(result.Lines, line => line.Jurisdiction.StartsWith("US-PA-", StringComparison.Ordinal));

        Assert.Equal(resident ? "US-PA-PHILADELPHIA-R" : "US-PA-PHILADELPHIA-NR", local.TaxCode);
        Assert.Equal(expected, local.Amount, 2);
        Assert.DoesNotContain(result.Problems, problem => problem.TaxCode is "US-PA-EIT" or "US-PA-LST");
    }

    // The worked examples of the two employer handbooks for 2026, in dollars a year.
    [Theory]
    [InlineData("US-OR-METRO", 300000, 942)]
    [InlineData("US-OR-MULTNOMAH", 300000, 1413)]
    [InlineData("US-OR-MULTNOMAH", 450000, 4325)]
    [InlineData("US-OR-METRO", 205000, 0)]
    public async Task ThePortlandAreasTaxes_MatchTheHandbooks(string place, decimal wages, decimal expected)
    {
        var request = Request("US-OR", null);

        request.PayDate = new DateOnly(2026, 6, 15);
        request.PeriodsPerYear = 1;
        request.WorkJurisdictions = ["US", "US-OR", place];
        request.Income[IncomeTaxCategories.IncomeTax] = wages;

        var result = await ShippedTaxRules.Read("us-or-2026").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, Math.Round(result.Lines.Where(line => line.Jurisdiction == place).Sum(line => line.Amount), 0));
    }

    [Theory]
    [InlineData(null, null, 942)]
    [InlineData("true", null, 0)]
    [InlineData("true", "50", 50)]
    [InlineData(null, "50", 992)]
    public async Task TheMetroTax_FollowsTheOptForm_WithoutChangingTheCountys(string optedOut, string amount, decimal expected)
    {
        var request = Request("US-OR", null, ("Exempt:US-OR-METRO", optedOut), ("ExtraWithholding:US-OR-METRO", amount));

        request.PayDate = new DateOnly(2026, 6, 15);
        request.PeriodsPerYear = 1;
        request.WorkJurisdictions = ["US", "US-OR", "US-OR-METRO", "US-OR-MULTNOMAH"];
        request.Income[IncomeTaxCategories.IncomeTax] = 300000m;

        var result = await ShippedTaxRules.Read("us-or-2026").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, Math.Round(result.Lines.Where(line => line.Jurisdiction == "US-OR-METRO").Sum(line => line.Amount), 0));
        Assert.Equal(1413m, Math.Round(result.Lines.Where(line => line.Jurisdiction == "US-OR-MULTNOMAH").Sum(line => line.Amount), 0));
    }

    [Theory]
    [InlineData("US-MO-STLOUIS", "US-MO-CLAYTON", true, true)]
    [InlineData("US-MO-CLAYTON", "US-MO-STLOUIS", true, false)]
    [InlineData("US-MO-CLAYTON", "US-MO-CLAYTON", false, false)]
    public async Task StLouis_TaxesItsResidentsAndItsWork_AndTheEmployerForTheWork(string work, string home, bool earnings, bool payroll)
    {
        var request = Request("US-MO", null);

        request.WorkJurisdictions = ["US", "US-MO", work];
        request.HomeJurisdictions = ["US", "US-MO", home];

        var result = await ShippedTaxRules.Read("us-mo-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(earnings, result.Lines.Any(line => line.TaxCode == "US-MO-STLOUIS-EIT" && line.Amount == Pay * 0.01m));
        Assert.Equal(payroll, result.Lines.Any(line => line.TaxCode == "US-MO-STLOUIS-PET"));
    }

    [Theory]
    [InlineData("US-NJ-NEWARK", "US-NJ-JERSEYCITY", true)]
    [InlineData("US-NJ-NEWARK", "US-NJ-NEWARK", true)]
    [InlineData("US-NJ-JERSEYCITY", "US-NJ-NEWARK", true)]
    [InlineData("US-NJ-JERSEYCITY", "US-NJ-JERSEYCITY", false)]
    public async Task ANewJerseyCitysPayrollTax_IsTheEmployers_AndJerseyCitysLeavesItsResidentsOut(string work, string home, bool owed)
    {
        var request = Request("US-NJ", null);

        request.WorkJurisdictions = ["US", "US-NJ", work];
        request.HomeJurisdictions = ["US", "US-NJ", home];

        var result = await ShippedTaxRules.Read("us-nj-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);
        var line = result.Lines.SingleOrDefault(line => line.TaxCode.EndsWith("-PET", StringComparison.Ordinal));

        Assert.Equal(owed, line is not null);
        Assert.True(line is null || (line.TaxCode == work + "-PET" && line.Payer == IncomeTaxPayer.Employer && line.Amount == Pay * 0.01m));
    }

    [Theory]
    [InlineData("US-OH", "US-OH-COLUMBUS", false)]
    [InlineData("US-KY", "US-KY-DANVILLE", true)]
    [InlineData("US-KY", "US-KY-LEXINGTON", false)]
    [InlineData("US-NJ", "US-NJ-TRENTON", false)]
    public async Task APlaceWithoutARule_IsSaid_WhereMostPlacesTaxPay(string state, string place, bool said)
    {
        var request = Request(state, null);

        request.WorkJurisdictions = ["US", state, place];

        var result = await ShippedTaxRules.Read($"us-{state[3..].ToLowerInvariant()}-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(said, result.Warnings.Any(warning => warning.Contains(place + ",", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("US-KY-LEXINGTON", "US-KY-LEXINGTON", 2)]
    [InlineData("US-KY-LEXINGTON", "US-KY-GEORGETOWN", 1)]
    [InlineData("US-KY-GLASGOW", "US-KY-LEXINGTON", 1)]
    [InlineData("US-KY-LOUISVILLE", "US-KY-LOUISVILLE", 1)]
    [InlineData("US-KY-LOUISVILLE", "US-KY-GLASGOW", 1)]
    public async Task KentuckysLicenseFees_AreForWorkInThePlace_AndASchoolDistrictsForItsResidents(string work, string home, int lines)
    {
        var request = Request("US-KY", null);

        request.WorkJurisdictions = ["US", "US-KY", work];
        request.HomeJurisdictions = ["US", "US-KY", home];

        var result = await ShippedTaxRules.Read("us-ky-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);
        var fees = result.Lines.Where(line => line.Jurisdiction.StartsWith("US-KY-", StringComparison.Ordinal)).ToList();

        Assert.Equal(lines, fees.Count);
        Assert.All(fees, line => Assert.Equal(work, line.Jurisdiction));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task DenversMonthlyTaxes_AreForWorkThere_AndTheEmployersStaysWhenAnotherOneWithholds(bool withheldElsewhere, int lines)
    {
        var request = Request("US-CO", null);

        request.WorkJurisdictions = ["US", "US-CO", "US-CO-DENVER"];

        if (withheldElsewhere)
        {
            request.ExemptPrograms = ["US-CO-DENVER-OPT"];
        }

        var result = await ShippedTaxRules.Read("us-co-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);
        var taxes = result.Lines.Where(line => line.Jurisdiction == "US-CO-DENVER").ToList();

        Assert.Equal(lines, taxes.Count);
        Assert.Contains(taxes, line => line.Payer == IncomeTaxPayer.Employer);
    }

    [Theory]
    [InlineData(52, 26, 0, 2)]
    [InlineData(10, 26, 0, 10)]
    [InlineData(52, 26, 51, 1)]
    [InlineData(52, 26, 52, 0)]
    public async Task AYearlyAmount_IsSpreadOverThePays_AndNeverPassesTheYears(decimal yearly, int periods, decimal withheld, decimal expected)
    {
        var rules = Local(new Dictionary<string, decimal> { ["LocalYearlyAmount.WORK"] = yearly, ["LocalYearlyAmountAtOnce"] = 10m }, null);
        var request = Request("US-PA", null, ("WorkLocalCode", "WORK"));

        request.PeriodsPerYear = periods;
        request.TaxesToDate["US-PA-LOCAL"] = new IncomeTaxToDate { YearTax = withheld };

        Assert.Equal(expected, Assert.Single((await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);
    }

    [Theory]
    [InlineData(499, 0, 0, 0)]
    [InlineData(500, 0, 0, 5.75)]
    [InlineData(300, 200, 0, 5.75)]
    [InlineData(300, 600, 5.75, 0)]
    public async Task AMonthlyAmount_IsTakenOnce_OnThePayThatReachesTheMonthsAmount(decimal pay, decimal earlier, decimal taken, decimal expected)
    {
        var rules = Local([], null);
        var rule = rules.Rules[0];

        rule.MonthlyAmount = 5.75m;
        rule.MonthlyThreshold = 500m;

        var request = Request("US-PA", null);

        request.Income[IncomeTaxCategories.IncomeTax] = pay;
        request.TaxesToDate[rule.TaxCode] = new IncomeTaxToDate { MonthTax = taken, MonthTaxableIncome = earlier };

        Assert.Equal(expected, Assert.Single((await rules.Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);
    }

    [Theory]
    [InlineData("18000", "2026-06-15", 2.5)]
    [InlineData("03352", "2026-06-15", 1.95)]
    [InlineData("86492", "2026-06-30", 0d)]
    [InlineData("86492", "2026-07-01", 1d)]
    [InlineData("9158", "2026-04-30", null)]
    [InlineData("9158", "2026-05-01", 2d)]
    [InlineData("00000", "2027-06-15", 0d)]
    public async Task AnOhioMunicipalitysTax_IsForTheWorkThere_AtTheRateOfTheDay(string code, string payDate, double? percent)
    {
        var request = Request("US-OH", null, ("WorkLocalCode", code));

        request.PayDate = DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture);

        var result = await ShippedTaxRules.Read($"us-oh-{payDate[..4]}").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        if (percent is null)
        {
            Assert.Equal(IncomeTaxProblemCodes.NoLocalCode, Assert.Single(result.Problems, problem => problem.TaxCode == "US-OH-MUNI").Code);

            return;
        }

        Assert.DoesNotContain(result.Problems, problem => problem.TaxCode == "US-OH-MUNI");
        Assert.Equal(Pay * (decimal)percent.Value / 100m, result.Lines.Where(line => line.TaxCode == "US-OH-MUNI").Sum(line => line.Amount), 2);
    }

    [Fact]
    public async Task AnOhioMunicipalitysTax_IsOnRetirementDeferralsToo()
    {
        var request = Request("US-OH", null, ("WorkLocalCode", "18000"));

        request.Income["IncomeTax@US-OH-MUNI"] = Pay + 100m;

        var line = Assert.Single((await ShippedTaxRules.Read("us-oh-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken)).Lines, line => line.TaxCode == "US-OH-MUNI");

        Assert.Equal(Math.Round((Pay + 100m) * 0.025m, 2), line.Amount, 2);
        Assert.Equal("18000", line.LocalCode);
    }

    [Theory]
    [InlineData("US-WV-HUNTINGTON", 52, 0, 0, 5)]
    [InlineData("US-WV-HUNTINGTON", 26, 0, 0, 10)]
    [InlineData("US-WV-HUNTINGTON", 24, 0, 0, 10.83)]
    [InlineData("US-WV-HUNTINGTON", 26, 10, 10, 0)]
    [InlineData("US-WV-HUNTINGTON", 26, 0, 255, 5)]
    [InlineData("US-WV-MORGANTOWN", 26, 0, 0, 6)]
    public async Task AWestVirginiaServiceFee_IsForEachWeek_AndOnceAPeriod(string place, int periods, decimal period, decimal year, decimal expected)
    {
        var request = Request("US-WV", null);

        request.PeriodsPerYear = periods;
        request.WorkJurisdictions = ["US", "US-WV", place];
        request.TaxesToDate[place + "-OPT-EE"] = new IncomeTaxToDate { PeriodTax = period, YearTax = year };

        var result = await ShippedTaxRules.Read("us-wv-2027").Provider().CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, Assert.Single(result.Lines, line => line.Jurisdiction == place).Amount, 2);
    }

    // A figure of the state's register, by the code of a place.
    private static decimal Register(string file, string code, string column)
    {
        var lines = File.ReadAllLines(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "US-PA", file));
        var index = Array.IndexOf(lines[0].Split(','), column);

        return lines.FirstOrDefault(line => line.StartsWith(code + ",", StringComparison.Ordinal)) is { } row
            ? decimal.Parse(row.Split(',')[index], System.Globalization.CultureInfo.InvariantCulture)
            : 0m;
    }

    // The shipped rules' provider with one local rule of its own, for how a kind of tax is worked out.
    private static ShippedTaxRules Local(Dictionary<string, decimal> parameters, string method)
    {
        var rules = ShippedTaxRules.Read("us-pa-2027");

        rules.Rules.Clear();
        rules.Rules.Add(new IncomeTaxRule
        {
            ItemId = "local",
            Name = "Local tax",
            TaxCode = "US-PA-LOCAL",
            Jurisdiction = parameters.Count == 0 ? "US-PA" : "US-PA-LOCAL",
            CollectedBy = "US-PA",
            ElectionsFrom = "US-PA",
            UsesElections = true,
            Category = IncomeTaxCategories.IncomeTax,
            Payer = IncomeTaxPayer.Employee,
            Source = method ?? IncomeTaxRuleSources.FixedAmount,
            Method = method ?? TaxCalculationMethodNames.FixedAmount,
            Parameters = parameters,
            EffectiveFrom = new DateOnly(2027, 1, 1),
            EffectiveTo = new DateOnly(2027, 12, 31),
        });

        return rules;
    }

    private static Task<IncomeTaxResult> CalculateAsync(ShippedTaxRules rules, string state, params (string Name, string Value)[] certificate)
        => CalculateAsync(rules, state, home: null, certificate);

    private static Task<IncomeTaxResult> CalculateAsync(ShippedTaxRules rules, string state, string home, params (string Name, string Value)[] certificate)
        => rules.Provider().CalculateAsync(Request(state, home, certificate), TestContext.Current.CancellationToken);

    private static IncomeTaxRequest Request(string state, string home, params (string Name, string Value)[] certificate)
    {
        var request = new IncomeTaxRequest
        {
            PayDate = new DateOnly(2027, 6, 15),
            PeriodsPerYear = 26,
            RegisteredJurisdictions = [state],
            HomeJurisdictions = ["US", home ?? state],
            WorkJurisdictions = ["US", state],
            Elections =
            [
                new IncomeTaxElection
                {
                    Jurisdiction = state,
                    Values = certificate.Where(field => field.Value is not null).ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal),
                },
            ],
        };

        request.Income[IncomeTaxCategories.IncomeTax] = Pay;
        request.Income[IncomeTaxCategories.SocialInsurance] = Pay;

        return request;
    }
}
