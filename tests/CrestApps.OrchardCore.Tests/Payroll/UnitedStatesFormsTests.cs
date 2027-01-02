using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The United States forms the recipe ships, on worked figures: the W-2's tips and overtime of 2026, and what a site
/// that has the forms already gets from a newer recipe.
/// </summary>
public sealed class UnitedStatesFormsTests
{
    private static readonly PayCode _regular = Code("reg", PayCodeClass.Earning);
    private static readonly PayCode _tips = Code("tips", PayCodeClass.Earning, kind: PayCodeKinds.Tips);
    private static readonly PayCode _trumpAccount = Code("ta", PayCodeClass.EmployerContribution, settings => settings.FormBoxes = ["W2:12TA"]);

    private static readonly PayCode _overtime = Code("ot", PayCodeClass.Earning, kind: PayCodeKinds.Overtime, multiplier: 1.5m);

    private static readonly Dictionary<string, PayCode> _codes = new[] { _regular, _tips, _trumpAccount, _overtime }.ToDictionary(code => code.ItemId, StringComparer.Ordinal);

    // The yearly values version 1 shipped of those a later version adds years to.
    private static readonly HashSet<(string Name, int Year)> _shippedValues = [("ReportingThreshold", 1982), ("ReportingThreshold", 2026)];

    [Fact]
    public void TheW2_ReportsCashTipsAsCodeTP_WithTheOccupationCodesInBox14b_AndLeavesBoxes1And5()
    {
        var w2 = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2);

        // 340.00 of charged tips and 60.00 of cash tips the employee reported, on top of 1,000.00 of wages.
        var statements = new[]
        {
            Statement("lee", "Lee Park", new DateOnly(2026, 11, 20), Earn(1000), Earn(340, "tips"), Earn(60, "tips"), Contribute(500, "ta"),
                Tax(UnitedStatesTaxCodes.IncomeTax, "US", 1400, 100), Tax(UnitedStatesTaxCodes.SocialSecurity, "US", 1400, 86.80m), Tax(UnitedStatesTaxCodes.Medicare, "US", 1400, 20.30m)),
        };

        var filing = PayrollTaxFormRecipes.Prepare(w2, statements, _codes, 2026, profiles: Profiles(("lee", ["102", "101"])));
        var lee = Assert.Single(filing.People);

        Assert.Equal((400m, 1400m, 1400m, 500m), (lee.Boxes["12TP"], lee.Boxes["1"], lee.Boxes["5"], lee.Boxes["12TA"]));
        Assert.Equal("102, 101", lee.Codes["14b"]);
        Assert.Empty(lee.ToCheck);
        Assert.DoesNotContain(filing.Notes, note => note.Contains("occupation", StringComparison.Ordinal));

        // Codes TA, TP and TT are not on the W-3.
        Assert.DoesNotContain(filing.Boxes.Keys, box => box is "12TP" or "12TA" or "12TT");

        // The statement prints the code as a text, and no code TT without overtime.
        var printed = PayrollTaxStatementDocument.TextsFor(w2, lee, new Employer()).Boxes;

        Assert.Contains(printed, box => box.Label.StartsWith("14b", StringComparison.Ordinal) && box.Text == "102, 101");
        Assert.DoesNotContain(printed, box => box.Label.StartsWith("12 Code TT", StringComparison.Ordinal));

        // The SSA file holds them all, but not cash tips without the occupation codes.
        Assert.Equal(string.Empty, UnitedStatesEfw2.Unwritten(lee.Boxes, lee.Codes));
        Assert.Equal("14b without an occupation code", UnitedStatesEfw2.Unwritten(lee.Boxes));
        Assert.Equal("1 -5.00", UnitedStatesEfw2.Unwritten(new Dictionary<string, decimal> { ["1"] = -5, ["2"] = 3, ["12D"] = 1 }));
    }

    [Theory]
    [InlineData(400, 1400, 400)]
    [InlineData(400, 300, 300)]
    [InlineData(400, 0, 0)]
    [InlineData(-400, -1400, -400)]
    [InlineData(-400, -300, -300)]
    [InlineData(-400, 1000, -400)]
    [InlineData(-400, 0, 0)]
    [InlineData(400, -100, 0)]
    public void TaxedTips_AreWithinTheTaxedWages_AlsoWhenAQuarterTakesThemBack(int tips, int taxable, int expected)
    {
        var form = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941);
        var statement = Statement("lee", "Lee Park", new DateOnly(2027, 2, 5), Earn(tips, "tips"), Tax(UnitedStatesTaxCodes.SocialSecurity, "US", taxable, 1));

        Assert.Equal(expected, PayrollTaxFormRecipes.Prepare(form, [statement], _codes, 2027, 1, profiles: Profiles(("lee", []))).Boxes.GetValueOrDefault("5b"));
    }

    [Fact]
    public void AW2WithTipsAndNoOccupation_IsNoted_AndOneWithoutTipsIsNot()
    {
        var w2 = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2);
        var statements = new[]
        {
            Statement("lee", "Lee Park", new DateOnly(2026, 11, 20), Earn(1000), Earn(400, "tips")),
            Statement("kim", "Kim Ross", new DateOnly(2026, 11, 20), Earn(1000)),
        };

        var filing = PayrollTaxFormRecipes.Prepare(w2, statements, _codes, 2026, profiles: Profiles(("lee", []), ("kim", ["102"])));

        Assert.Single(filing.Notes, note => note.Contains("occupation", StringComparison.Ordinal) && note.StartsWith("Lee Park", StringComparison.Ordinal));

        var kim = filing.People.Single(person => person.Name == "Kim Ross");
        var lee = filing.People.Single(person => person.Name == "Lee Park");

        // Kim has an occupation but no tips, so box 14b stays empty.
        Assert.Empty(kim.Codes);
        Assert.Empty(kim.ToCheck);
        Assert.Equal(["14b"], lee.ToCheck);
    }

    [Fact]
    public void TheW2_ReportsQualifiedOvertimeAsCodeTT_AndAsksAboutWhatWasntRecorded()
    {
        var w2 = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2);

        PayStatementLine Overtime(decimal? qualified)
            => new() { Type = PayLineType.Earning, PayCodeId = "ot", Hours = 10, Rate = 30, Amount = 300, QualifiedOvertime = qualified };

        PayStatementLine Regular()
            => new() { Type = PayLineType.Earning, PayCodeId = "reg", Hours = 80, Rate = 20, Amount = 1600 };

        var statements = new[]
        {
            Statement("lee", "Lee Park", new DateOnly(2026, 11, 20), Regular(), Overtime(100)),
            Statement("kim", "Kim Ross", new DateOnly(2026, 11, 20), Regular(), Overtime(null)),
        };

        var filing = PayrollTaxFormRecipes.Prepare(w2, statements, _codes, 2026, profiles: Profiles(("lee", []), ("kim", [])), rules: CrestApps.OrchardCore.Tests.Taxation.ShippedTaxRules.Read("united-states-2026").Rules);
        var (kim, lee) = (filing.People[0], filing.People[1]);

        Assert.Equal((100m, 1900m), (lee.Boxes["12TT"], lee.Boxes["1"]));
        Assert.Empty(lee.ToCheck);

        // Kim's was paid before it was recorded: worked out from the hours and rates, and listed for a person to check.
        Assert.Equal(100m, kim.Boxes["12TT"]);
        Assert.Equal(["12TT"], kim.ToCheck);
        Assert.Single(filing.Notes, note => note.StartsWith("Kim Ross", StringComparison.Ordinal) && note.Contains("code TT", StringComparison.Ordinal));

        // With no federal rule of the year nothing is worked out, and the note says so instead.
        var withoutRule = PayrollTaxFormRecipes.Prepare(w2, statements, _codes, 2026, profiles: Profiles(("lee", []), ("kim", [])));

        Assert.Equal(0m, withoutRule.People[0].Boxes.GetValueOrDefault("12TT"));
        Assert.Equal(["12TT"], withoutRule.People[0].ToCheck);
        Assert.Contains("no federal income tax rule", Assert.Single(withoutRule.Notes, note => note.Contains("code TT", StringComparison.Ordinal)), StringComparison.Ordinal);

        // Codes TP and TT began in 2026.
        var before = PayrollTaxFormRecipes.Prepare(w2, [Statement("kim", "Kim Ross", new DateOnly(2025, 11, 21), Regular(), Overtime(null), Earn(100, "tips"))], _codes, 2025, profiles: Profiles(("kim", [])));

        Assert.Equal((0m, 0m), (before.People[0].Boxes.GetValueOrDefault("12TT"), before.People[0].Boxes.GetValueOrDefault("12TP")));
        Assert.Empty(before.People[0].ToCheck);
    }

    [Fact]
    public void The1099Nec_ReportsTipsWithTheirOccupation_AndOvertime_InsideBox1a()
    {
        var form = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form1099Nec);
        var codes = new Dictionary<string, PayCode>(_codes, StringComparer.Ordinal) { ["cot"] = Code("cot", PayCodeClass.Earning, settings => settings.FormBoxes = ["US-1099NEC:1d"]) };
        var profiles = Profiles(("ana", ["602"]), ("bo", []), ("cy", []));

        foreach (var profile in profiles.Values)
        {
            profile.WorkerType = PayWorkerType.Contractor;
        }

        var day = new DateOnly(2026, 11, 20);
        var filing = PayrollTaxFormRecipes.Prepare(form, [
            Statement("ana", "Ana", day, Earn(2300), Earn(500, "tips"), Earn(200, "cot")),
            Statement("bo", "Bo", day, Earn(3000)),
            Statement("cy", "Cy", day, Earn(2500), Earn(100, "tips")),
        ], codes, 2026, profiles: profiles);
        var (ana, bo, cy) = (filing.People[0], filing.People[1], filing.People[2]);

        // 500.00 of tips and 200.00 of overtime are inside the 3,000.00 of box 1a.
        Assert.Equal((3000m, 500m, 200m), (ana.Boxes["1"], ana.Boxes["1b"], ana.Boxes["1d"]));
        Assert.Equal("602", ana.Codes["1c"]);

        // A contractor with neither has the form as before: nothing more is printed.
        Assert.Equal((3000m, 0m), (bo.Boxes["1"], bo.Boxes.GetValueOrDefault("1b")));
        Assert.Empty(bo.Codes);
        Assert.Equal(["1a Nonemployee compensation", "4 Federal income tax withheld"], PayrollTaxStatementDocument.TextsFor(form, bo, new Employer()).Boxes.Select(box => box.Label));

        // Tips with no occupation are noted.
        Assert.Single(filing.Notes, note => note.StartsWith("Cy", StringComparison.Ordinal) && note.Contains("box 1c", StringComparison.Ordinal));
        Assert.Equal(["1c"], cy.ToCheck);
        Assert.Equal((3m, 8600m), (filing.Boxes["3"], filing.Boxes["5"]));
        Assert.Contains("IRIS", form.FilingInstructions, StringComparison.Ordinal);
        Assert.Contains("iris", form.FilingUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void The1099Nec_ListsWhatWasPaidForEachState_OfTheWorkSiteElseOfTheHome()
    {
        var form = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form1099Nec);
        var profiles = Profiles(("ana", []), ("bo", []), ("cy", []));

        foreach (var profile in profiles.Values)
        {
            profile.WorkerType = PayWorkerType.Contractor;
            profile.HomeAddress = new Address { Country = "US", Region = "NC", City = "Durham" };
        }

        // Ana moved in July, Bo works at a site in Ohio, and Cy lives in Canada.
        profiles["profile-ana"].MoveTo(new Address { Country = "US", Region = "SC", City = "Greer" }, new DateOnly(2026, 7, 1));
        profiles["profile-bo"].WorkSiteTeamId = "site";
        profiles["profile-cy"].HomeAddress = new Address { Country = "CA", Region = "ON", City = "Ottawa" };

        var filing = PayrollTaxFormRecipes.Prepare(
            form,
            [
                Statement("ana", "Ana", new DateOnly(2026, 3, 20), Earn(3000)),
                Statement("ana", "Ana", new DateOnly(2026, 11, 20), Earn(1000)),
                Statement("bo", "Bo", new DateOnly(2026, 11, 20), Earn(5000)),
                Statement("cy", "Cy", new DateOnly(2026, 11, 20), Earn(2500)),
            ],
            _codes,
            2026,
            employer: new Employer { Registrations = [new EmployerTaxRegistration { Jurisdiction = "US-NC", AccountId = "600123456" }] },
            profiles: profiles,
            workJurisdictions: new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                // The employer's own state, which says nothing of a contractor without a site.
                ["profile-ana"] = ["US-MI"],
                ["profile-bo"] = ["US", "US-OH-COLUMBUS"],
            });

        Assert.Equal([("US-NC", 3000m, 0m, "600123456"), ("US-SC", 1000m, 0m, null)], filing.People[0].JurisdictionAmounts.Select(amount => (amount.Jurisdiction, amount.Wages, amount.Tax, amount.AccountId)));
        Assert.Equal([("US-OH", 5000m)], filing.People[1].JurisdictionAmounts.Select(amount => (amount.Jurisdiction, amount.Wages)));
        Assert.Empty(filing.People[2].JurisdictionAmounts);
    }

    [Theory]
    [InlineData(UnitedStatesTaxForms.Form941, 2030, null)]
    [InlineData(UnitedStatesTaxForms.Form940, 2030, null)]
    [InlineData(UnitedStatesTaxForms.Form1099Nec, 2025, null)]
    [InlineData(UnitedStatesTaxForms.Form1099Nec, 2027, null)]
    [InlineData(UnitedStatesTaxForms.Form1099Nec, 2028, "ReportingThreshold")]
    public void OnlyAFigureSetEachYear_GetsOld(string name, int year, string old)
        => Assert.Equal(old is null ? [] : [old], TaxFormFormulaContext.OldValues(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, name), year).Select(value => value.Name));

    [Theory]
    [InlineData(2026, 2050, 1)]
    [InlineData(2027, 2050, 0)]
    [InlineData(2027, 2100, 1)]
    public void The1099NecThreshold_Is2000For2026_And2100For2027(int year, int paid, int forms)
    {
        var profiles = Profiles(("bo", []));

        profiles.Values.Single().WorkerType = PayWorkerType.Contractor;

        Assert.Equal(forms, PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form1099Nec), [Statement("bo", "Bo", new DateOnly(year, 11, 20), Earn(paid))], _codes, year, profiles: profiles).People.Count);
    }

    [Fact]
    public async Task AnAmountTypedOnADraft_ReplacesTheFormulas_IsKeptWhenPreparedAgain_AndIsTakenBack()
    {
        await using var harness = await HarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        await PayrollTaxFormRecipes.SeedAsync(harness, PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2);

        var (saved, again, removed, refused, noReason) = await harness.RunAsync(async services =>
        {
            var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single();
            var statement = Statement("lee", "Lee Park", new DateOnly(2026, 11, 20), Earn(1000, setup.BonusCodeId));

            statement.EmployerId = setup.EmployerId;
            statement.ProfileId = profile.ItemId;
            statement.RunId = setup.RunId;
            statement.Currency = "USD";
            await services.GetRequiredService<PayStatementStore>().CreateAsync(statement);

            var service = services.GetRequiredService<IPayrollFilingService>();
            var employer = await services.GetRequiredService<IEmployerManager>().FindByIdAsync(setup.EmployerId);
            var filing = (await service.PrepareAsync(employer, UnitedStatesTaxForms.FormW2, 2026, 0, filer)).Filing;

            PayrollFilingCorrection Typed(string box, decimal amount, string reason = "From the paper records")
                => new() { ProfileId = profile.ItemId, Box = box, Amount = amount, Reason = reason };

            var wrongBox = await service.CorrectAsync(filing, Typed("1", 5), false, filer);
            var silent = await service.CorrectAsync(filing, Typed("12TT", 5, " "), false, filer);
            var first = await service.CorrectAsync(filing, Typed("12TT", 125.50m), false, filer);

            Assert.True(first.Succeeded, string.Join(" ", first.Errors));

            var typed = first.Filing.People.Single().Boxes["12TT"];
            var prepared = (await service.PrepareAsync(employer, UnitedStatesTaxForms.FormW2, 2026, 0, filer)).Filing;
            var kept = (prepared.People.Single().Boxes["12TT"], prepared.Corrections.Single().EnteredBy, prepared.Corrections.Single().Reason);
            var back = await service.CorrectAsync(prepared, Typed("12TT", 0), true, filer);

            return (typed, kept, (back.Filing.People.Single().Boxes.GetValueOrDefault("12TT"), back.Filing.Corrections.Count), wrongBox.Succeeded, silent.Succeeded);
        });

        Assert.Equal(125.50m, saved);
        Assert.Equal((125.50m, "filer", "From the paper records"), again);
        Assert.Equal((0m, 0), removed);
        Assert.False(refused);
        Assert.False(noReason);
    }

    [Fact]
    public void TipsAboveTheWageBase_ArentOnLine5b_ForEachPerson()
    {
        // Lee's wages reached the wage base: 100 of 5,000 is taxed. Ana's 900 of wages and 100 of tips all are.
        var statements = new[]
        {
            Statement("lee", "Lee Park", new DateOnly(2026, 11, 20), Earn(4000), Earn(1000, "tips"), Tax(UnitedStatesTaxCodes.SocialSecurity, "US", 100, 6.20m)),
            Statement("ana", "Ana Diaz", new DateOnly(2026, 11, 20), Earn(900), Earn(100, "tips"), Tax(UnitedStatesTaxCodes.SocialSecurity, "US", 1000, 62m)),
        };
        var filing = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941), statements, _codes, 2026, 4, profiles: Profiles(("lee", []), ("ana", [])));

        Assert.Equal((900m, 200m), (filing.Boxes["5a"], filing.Boxes["5b"]));
    }

    [Fact]
    public void TheW2sSocialSecurityTips_AreWhatTheQuartersReported()
    {
        // Lee reaches the wage base in the third quarter: 300 of its 1,000 of pay is taxed, 200 of them tips, and nothing
        // of the fourth quarter's is. The W-3's boxes 3 and 7 are the sums of the 941s' lines 5a and 5b (Form W-3, "Reconciling").
        var third = Statement("lee", "Lee Park", new DateOnly(2026, 9, 18), Earn(800), Earn(200, "tips"), Tax(UnitedStatesTaxCodes.SocialSecurity, "US", 300, 18.60m));
        var fourth = Statement("lee", "Lee Park", new DateOnly(2026, 11, 20), Earn(700), Earn(500, "tips"), Tax(UnitedStatesTaxCodes.SocialSecurity, "US", 0, 0));
        var profiles = Profiles(("lee", ["101"]));
        var quarter = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941);
        var year = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2), [third, fourth], _codes, 2026, profiles: profiles);
        var quarters = new[] { PayrollTaxFormRecipes.Prepare(quarter, [third], _codes, 2026, 3, profiles: profiles), PayrollTaxFormRecipes.Prepare(quarter, [fourth], _codes, 2026, 4, profiles: profiles) };

        Assert.Equal((100m, 200m), (year.Boxes["3"], year.Boxes["7"]));
        Assert.Equal((100m, 200m), (quarters.Sum(filing => filing.Boxes["5a"]), quarters.Sum(filing => filing.Boxes["5b"])));
    }

    [Fact]
    public void AlabamasA1_CountsOnlyPeopleTaxWasWithheldFrom()
    {
        var filing = PayrollTaxFormRecipes.Prepare(
            PayrollTaxFormRecipes.Form("payroll-tax-forms-us-al.recipe.json", "US-AL-A1"),
            [
                Statement("lee", "Lee Park", new DateOnly(2027, 2, 5), Earn(1000), Tax("US-AL-SIT", "US-AL", 1000, 30)),
                Statement("ana", "Ana Diaz", new DateOnly(2027, 2, 5), Earn(50), Tax("US-AL-SIT", "US-AL", 50, 0)),
            ],
            _codes, 2027, 1, profiles: Profiles(("lee", []), ("ana", [])));

        Assert.Equal(1m, filing.Boxes["2"]);
    }

    [Fact]
    public void OregonsHours_AreThoseWorked_ASalarysIncluded_WithoutLeave()
    {
        var leave = Code("pto", PayCodeClass.Earning, kind: PayCodeKinds.PaidTimeOff);
        var codes = new Dictionary<string, PayCode>(_codes, StringComparer.Ordinal) { [leave.ItemId] = leave };
        var hourly = Statement("lee", "Lee Park", new DateOnly(2027, 2, 5), Earn(1200), Earn(400, "pto"), Tax("US-OR-WBF-EE", "US-OR", 1600, 1));
        var salaried = Statement("ana", "Ana Diaz", new DateOnly(2027, 2, 5), Earn(2000), Tax("US-OR-WBF-EE", "US-OR", 2000, 1));

        (hourly.Lines[0].Hours, hourly.Lines[1].Hours) = (60, 20);
        (salaried.SalariedHours, salaried.SalariedHoursWorked) = (80, 72);

        var filing = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form("payroll-tax-forms-us-or.recipe.json", "US-OR-OQ"), [hourly, salaried], codes, 2027, 1, profiles: Profiles(("lee", []), ("ana", [])));

        Assert.Equal(132m, filing.Boxes["27"]);
    }

    [Fact]
    public void SomeonePaidAfterTheQuarter_CountsInTheMonthTheyWorked()
    {
        var march = Statement("lee", "Lee Park", new DateOnly(2027, 4, 1), Earn(1000), Tax("US-NY-SUI", "US-NY", 1000, 10));
        var april = Statement("ana", "Ana Diaz", new DateOnly(2027, 4, 23), Earn(1000), Tax("US-NY-SUI", "US-NY", 1000, 10));

        (march.PeriodStart, march.PeriodEnd) = (new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31));
        (april.PeriodStart, april.PeriodEnd) = (new DateOnly(2027, 4, 5), new DateOnly(2027, 4, 18));

        var profiles = Profiles(("lee", []), ("ana", []));
        var state = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form("payroll-tax-forms-us-ny.recipe.json", "US-NY-NYS45"), [], _codes, 2027, 1, profiles: profiles, later: [march, april]);
        var federal = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941), [], _codes, 2027, 1, profiles: profiles, later: [march, april]);

        // Their pay is the next quarter's.
        Assert.Equal([0m, 0m, 1m], WorkersOf("US-NY-NYS45").Select(line => state.Boxes[line]));
        Assert.Equal((1m, 0m), (federal.Boxes["1"], federal.Boxes["2"]));

        static IEnumerable<string> WorkersOf(string form)
            => PayrollTaxFormRecipes.Form("payroll-tax-forms-us-ny.recipe.json", form).Fields.Where(field => field.Formula?.StartsWith("WORKERS(", StringComparison.Ordinal) == true).Select(field => field.Number);
    }

    [Fact]
    public async Task ASiteThatHasTheForms_GetsWhatIsNew_AndKeepsWhatItChangedOrRemoved()
    {
        await using var harness = await HarnessAsync();

        var shipped = PayrollTaxFormRecipes.Forms(PayrollTaxFormRecipes.UnitedStates);

        // The forms as version 1 shipped them, with the site's own changes to the W-2: another label and formula for box
        // 1, box 12D removed and a box of its own.
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ITaxFormManager>();
            var added = await TaxFormRecipeSeeder.SeedAsync(manager, VersionOne(shipped), NullLogger.Instance);

            Assert.DoesNotContain(added, form => form.Name == UnitedStatesTaxForms.FormW2 && form.Fields.Any(field => field.Number == "12TP"));

            var w2 = await manager.FindByNameAsync(UnitedStatesTaxForms.FormW2);

            w2.Fields.Single(field => field.Number == "1").Label = "1 Our wages";
            w2.Fields.Single(field => field.Number == "1").Formula = "WAGES('IncomeTax') + 1";
            w2.Fields.Remove(w2.Fields.Single(field => field.Number == "12D"));
            w2.Fields.Add(new TaxFormField { Number = "14a", Label = "14a Union dues", Level = TaxFormFieldLevel.Recipient, AcceptsReportedAmounts = true });
            await manager.UpdateAsync(w2);
        });

        var first = await UpgradeAsync(harness, shipped);
        var second = await UpgradeAsync(harness, shipped);
        var w2 = await harness.RunAsync(services => services.GetRequiredService<ITaxFormManager>().FindByNameAsync(UnitedStatesTaxForms.FormW2), commit: false);

        Assert.Equal(UnitedStatesTaxFormsMigrations.Version2.Select(upgrade => upgrade.Form).Order(StringComparer.Ordinal), first.Order(StringComparer.Ordinal));
        Assert.Empty(second);

        // The forms the site didn't touch are now what a new site gets.
        var untouched = await harness.RunAsync(async services => (await services.GetRequiredService<ITaxFormManager>().GetAllAsync()).Where(form => form.Name != UnitedStatesTaxForms.FormW2).ToList(), commit: false);

        Assert.All(untouched, form =>
        {
            var fresh = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, form.Name);

            Assert.Equal(fresh.Fields.Select(field => (field.Number, field.Level, field.Label, field.Formula)), form.Fields.Select(field => (field.Number, field.Level, field.Label, field.Formula)));
            Assert.Equal(fresh.Values.Select(value => (value.Name, value.Year, value.Amount, value.Yearly)).Order(), form.Values.Select(value => (value.Name, value.Year, value.Amount, value.Yearly)).Order());
            Assert.Equal((fresh.Description, fresh.FilingInstructions, fresh.Checks.Count), (form.Description, form.FilingInstructions, form.Checks.Count));
            Assert.Equal((fresh.GetPayrollSettings().Workers, fresh.GetPayrollSettings().ListJurisdictionAmounts), (form.GetPayrollSettings().Workers, form.GetPayrollSettings().ListJurisdictionAmounts));
        });

        var box1 = w2.Fields.Single(field => field.Number == "1");

        Assert.Equal(("1 Our wages", "WAGES('IncomeTax') + 1"), (box1.Label, box1.Formula));
        Assert.DoesNotContain(w2.Fields, field => field.Number == "12D");
        Assert.Contains(w2.Fields, field => field.Number == "14a");
        Assert.Equal(["12T", "12TA", "12TP", "12TT", "12V"], w2.Fields.Select(field => field.Number).SkipWhile(number => number != "12T").Take(5));
        Assert.True(w2.Fields.Single(field => field.Number == "14b").IsText);
        Assert.Equal(["14b", "12TT", "12TT"], w2.Checks.Select(check => check.Field));
        Assert.NotNull(w2.FilingInstructions);
    }

    private static Task<List<string>> UpgradeAsync(CalendarTestHarness harness, IReadOnlyList<JsonObject> shipped)
        => harness.RunAsync(async services => (await TaxFormRecipeSeeder.UpgradeAsync(services.GetRequiredService<ITaxFormManager>(), shipped, UnitedStatesTaxFormsMigrations.Version2, NullLogger.Instance)).Select(form => form.Name).ToList());

    // The recipe's forms without what version 2 of the migration adds, which is what version 1 shipped.
    private static List<JsonObject> VersionOne(IReadOnlyList<JsonObject> forms)
    {
        var old = new List<JsonObject>();

        foreach (var form in forms.Select(form => form.DeepClone().AsObject()))
        {
            var upgrade = UnitedStatesTaxFormsMigrations.Version2.FirstOrDefault(upgrade => upgrade.Form == form["Name"]!.GetValue<string>());

            if (upgrade?.IsNew == true)
            {
                continue;
            }

            if (upgrade is not null)
            {
                form["Fields"] = new JsonArray([.. form["Fields"]!.AsArray().Where(field => !upgrade.Fields.Contains(field!["Number"]!.GetValue<string>())).Select(field => field!.DeepClone())]);

                form["Values"] = new JsonArray([.. form["Values"]!.AsArray().Where(value => !(upgrade.Values.Contains(value!["Name"]!.GetValue<string>()) && !_shippedValues.Contains((value["Name"]!.GetValue<string>(), value["Year"]!.GetValue<int>())))).Select(value => value!.DeepClone())]);

                foreach (var value in form["Values"]!.AsArray())
                {
                    value!.AsObject().Remove("Yearly");
                }

                foreach (var field in form["Fields"]!.AsArray().Where(field => upgrade.Labels.ContainsKey(field!["Number"]!.GetValue<string>())))
                {
                    field!["Label"] = upgrade.Labels[field["Number"]!.GetValue<string>()];
                }

                foreach (var field in form["Fields"]!.AsArray().Where(field => upgrade.Formulas.ContainsKey(field!["Number"]!.GetValue<string>())))
                {
                    field!["Formula"] = upgrade.Formulas[field["Number"]!.GetValue<string>()];
                }

                if (form["Name"]!.GetValue<string>() == UnitedStatesTaxForms.Form1099Nec)
                {
                    form["Properties"]!["PayrollTaxFormSettings"]!["ListJurisdictionAmounts"] = false;
                }

                if (upgrade.Checks)
                {
                    form["Checks"] = new JsonArray();
                }

                if (upgrade.Form == UnitedStatesTaxForms.Form941)
                {
                    form["Properties"]!["PayrollTaxFormSettings"]!["Workers"] = "Employees";
                }

                // Form 940 had line 5 first.
                if (upgrade.Form == UnitedStatesTaxForms.Form940)
                {
                    var fields = form["Fields"]!.AsArray();
                    var five = fields.Single(field => field!["Number"]!.GetValue<string>() == "5");

                    fields.Remove(five);
                    fields.Insert(0, five);
                }

                form["Description"] = upgrade.Description ?? form["Description"]!.GetValue<string>();
                form.Remove("FilingInstructions");
                form.Remove("FilingUrl");
            }

            old.Add(form);
        }

        return old;
    }

    private static Task<CalendarTestHarness> HarnessAsync()
        => PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore().AddTaxFormFunctions<UnitedStatesTaxFormFunctions>());

    private static Dictionary<string, EmployeePayProfile> Profiles(params (string Person, string[] Occupations)[] people)
        => people.ToDictionary(
            person => "profile-" + person.Person,
            person => new EmployeePayProfile { ItemId = "profile-" + person.Person, StaffMemberId = person.Person, TippedOccupationCodes = person.Occupations },
            StringComparer.Ordinal);

    private static PayStatement Statement(string person, string name, DateOnly payDate, params PayStatementLine[] lines)
        => new()
        {
            ItemId = $"{person}{payDate:yyyyMMdd}".PadRight(26, '0')[..26],
            StaffMemberId = person,
            ProfileId = "profile-" + person,
            EmployerId = "employer",
            PeriodStart = payDate.AddDays(-13),
            PeriodEnd = payDate,
            PayDate = payDate,
            Status = PayStatementStatus.Paid,
            Gross = lines.Where(line => line.Type == PayLineType.Earning).Sum(line => line.Amount),
            Snapshot = new PayStatementSnapshot { EmployeeName = name },
            Lines = [.. lines],
        };

    private static PayStatementLine Earn(decimal amount, string code = "reg")
        => new() { Type = PayLineType.Earning, PayCodeId = code, Amount = amount };

    private static PayStatementLine Contribute(decimal amount, string code)
        => new() { Type = PayLineType.EmployerContribution, PayCodeId = code, Payer = PayLinePayer.Employer, Amount = amount };

    private static PayStatementLine Tax(string code, string jurisdiction, decimal taxable, decimal amount)
        => new() { Type = PayLineType.Tax, TaxCode = code, Jurisdiction = jurisdiction, Payer = PayLinePayer.Employee, TaxableWages = taxable, Amount = amount };

    private static PayCode Code(string id, PayCodeClass payCodeClass, Action<PayrollPayCodeSettings> configure = null, string kind = PayCodeKinds.Regular, decimal multiplier = 1)
    {
        var code = new PayCode { ItemId = id, Code = id.ToUpperInvariant(), Name = id, Class = payCodeClass, Kind = kind, Multiplier = multiplier };
        var settings = PayrollPayCodeSettingsExtensions.DefaultsFor(code);

        configure?.Invoke(settings);
        code.Put(settings);

        return code;
    }
}
