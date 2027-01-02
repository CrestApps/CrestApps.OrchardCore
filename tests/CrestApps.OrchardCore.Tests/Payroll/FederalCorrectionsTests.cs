using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Forms W-2c, W-3c and 941-X from an amended filing: only what changes, on the worked examples of the instructions of
/// Form 941-X and the rules of the General Instructions for Forms W-2 and W-3.
/// </summary>
public sealed class FederalCorrectionsTests
{
    private static readonly FederalCorrections _corrections = new(null, null, new PassThroughStringLocalizer<FederalCorrections>());

    [Fact]
    public void Form941X_MultipliesEachDifferenceByItsRate()
    {
        // The instructions' examples: 7,000 for a line 5a of 9,000 is -2,000 and -248.00; the same 2,000 less of Medicare
        // wages is -58.00; 27,000 of wages over 200,000 left out is 243.00; line 7 is the difference itself.
        var lines = Correct(
            new() { ["3"] = 1000, ["5a"] = 9000, ["5c"] = 9000, ["5d"] = 0, ["2"] = 9000 },
            new() { ["3"] = 1400, ["5a"] = 7000, ["5c"] = 7000, ["5d"] = 27000, ["2"] = 7000 });

        Assert.Equal(["7000.00", "9000.00", "-2000.00", ""], lines["6"]);
        Assert.Equal(["1400.00", "1000.00", "400.00", "400.00"], lines["7"]);
        Assert.Equal(["7000.00", "9000.00", "-2000.00", "-248.00"], lines["8"]);
        Assert.Equal("-58.00", lines["12"][3]);
        Assert.Equal("243.00", lines["13"][3]);
        Assert.Equal("337.00", lines["23"][3]);
        Assert.Equal("337.00", lines["27"][3]);

        // Lines with no change are left out.
        Assert.False(lines.ContainsKey("11"));
        Assert.False(lines.ContainsKey("15"));
    }

    [Fact]
    public void AnUnchangedQuarter_HasNoForm941X()
    {
        var amended = new PayrollFiling { Form = UnitedStatesTaxForms.Form941, Year = 2026, Quarter = 1, Boxes = new() { ["2"] = 5 } };

        _corrections.CorrectReturn(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941), new PayrollFiling { Boxes = new() { ["2"] = 5 } }, amended);

        Assert.Empty(amended.Schedules);
        Assert.Contains("no Form 941-X", Assert.Single(amended.Notes), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData("5d", true)]
    [InlineData("5c", false)]
    public void TaxWithheldOfAnEarlierYear_CanOnlyBeCorrectedWhereTheReturnIsWrong_AndTheNoteSaysSo(string line, bool note)
    {
        var form = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941);
        var amended = new PayrollFiling { Form = UnitedStatesTaxForms.Form941, Year = 2026, Quarter = 1, Boxes = new() { [line] = 1200 } };

        _corrections.CorrectReturn(form, new PayrollFiling { Boxes = new() { [line] = 1000 } }, amended);

        Assert.Equal(note, amended.Notes.Any(text => text.Contains("earlier year", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheW2c_HasOnlyTheChangedBoxes_AndTheW3cTheirTotals()
    {
        var filed = new PayrollFiling
        {
            People =
            [
                Person("ana", "Ana Diaz", new() { ["1"] = 50000, ["2"] = 4000, ["12D"] = 1000, ["12AA"] = 500, ["12TP"] = 400 }, "102"),
                Person("bo", "Bo Lind", new() { ["1"] = 30000, ["2"] = 2000 }),
                Person("cy", "Cy Tran", new() { ["1"] = 20000, ["2"] = 1500 }),
                Person("dee", "Dee Moss", new() { ["1"] = 900, ["2"] = 0 }),
            ],
        };
        var amended = new PayrollFiling
        {
            People =
            [
                // Box 2 goes down, box 12D goes to zero, the occupation was wrong; box 1 stays.
                Person("ana", "Ana Diaz", new() { ["1"] = 50000, ["2"] = 3500, ["12D"] = 0, ["12AA"] = 700, ["12TP"] = 400 }, "103"),

                // Only the name was wrong.
                Person("bo", "Bo Lindqvist", new() { ["1"] = 30000, ["2"] = 2000 }),
                Person("cy", "Cy Tran", new() { ["1"] = 20000, ["2"] = 1500 }),
                Person("eli", "Eli Roy", new() { ["1"] = 100 }),
            ],
        };

        _corrections.CorrectStatements(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2), filed, amended);

        var forms = amended.Schedules.Where(schedule => schedule.Name == FederalCorrections.W2c).ToDictionary(schedule => schedule.StaffMemberId);

        Assert.Equal(["ana", "bo", "dee"], forms.Keys);
        Assert.Equal(["2 4000.00 3500.00", "12 1000.00 -0-", "12 500.00 700.00", "14b 102 103"], forms["ana"].Rows.Select(row => $"{row.Label.Split(' ')[0]} {string.Join(' ', row.Amounts)}"));

        // A changed name with no amounts is a Form W-2c of its own.
        Assert.Equal(["Bo Lind", "Bo Lindqvist"], Assert.Single(forms["bo"].Rows).Amounts);

        // Someone reported by mistake goes to zero; someone left out needs a Form W-2.
        Assert.Equal(["900.00", "-0-"], Assert.Single(forms["dee"].Rows).Amounts);
        Assert.Contains("original Form W-2", Assert.Single(amended.Notes), StringComparison.Ordinal);

        var totals = amended.Schedules.Single(schedule => schedule.Name == FederalCorrections.W3c);

        Assert.Equal(["1 900.00 -0-", "2 4000.00 3500.00", "12a 1500.00 700.00"], totals.Rows.Select(row => $"{row.Label.Split(' ')[0]} {string.Join(' ', row.Amounts)}"));
        Assert.Contains("the number of Forms W-2c: 3", totals.Note, StringComparison.Ordinal);
        Assert.Contains("Explain decreases here", totals.Note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("one", "two", true)]
    [InlineData("one", "one", false)]
    [InlineData(null, "two", false)]
    public void ANumberCorrectedBeforeItsLastDigits_IsAFormW2c(string filedHash, string hash, bool corrected)
    {
        var (before, now) = (Person("ana", "Ana Diaz", new() { ["1"] = 1000 }), Person("ana", "Ana Diaz", new() { ["1"] = 1000 }));

        (before.TaxIdHint, before.TaxIdHash) = ("6789", filedHash);
        (now.TaxIdHint, now.TaxIdHash) = ("6789", hash);

        var amended = new PayrollFiling { People = [now] };

        _corrections.CorrectStatements(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2), new PayrollFiling { People = [before] }, amended);

        var rows = amended.Schedules.Where(schedule => schedule.Name == FederalCorrections.W2c).SelectMany(schedule => schedule.Rows).ToList();

        Assert.Equal(corrected ? 1 : 0, rows.Count);
        Assert.All(rows, row => Assert.Contains("an earlier digit changed", row.Label, StringComparison.Ordinal));
    }

    [Fact]
    public void ANumberTypedWithOtherSpacing_IsTheSame()
    {
        static PayrollFilingPerson With(string hint, string hash)
            => new() { TaxIdHint = hint, TaxIdHash = hash };

        Assert.True(PayrollFilingTaxIds.AreSame(With(" 789", "one"), With("6789", "one")));
        Assert.False(PayrollFilingTaxIds.AreSame(With(" 789", null), With("6789", "one")));
    }

    [Fact]
    public void StateAndLocalAmounts_AreCorrectedByPlace()
    {
        var before = Person("ana", "Ana Diaz", new() { ["1"] = 1000 });
        var now = Person("ana", "Ana Diaz", new() { ["1"] = 1000 });

        before.JurisdictionAmounts = [new() { Jurisdiction = "US-MI", Wages = 1000, Tax = 40 }, new() { Jurisdiction = "US-MI-DETROIT", Name = "DETROIT", Wages = 1000, Tax = 24 }];
        now.JurisdictionAmounts = [new() { Jurisdiction = "US-MI", Wages = 1000, Tax = 42.5m }, new() { Jurisdiction = "US-OH", Wages = 300, Tax = 9 }];

        var amended = new PayrollFiling { People = [now] };

        _corrections.CorrectStatements(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2), new PayrollFiling { People = [before] }, amended);

        Assert.Equal(
            ["17 US-MI 40.00 42.50", "18 DETROIT 1000.00 -0-", "19 DETROIT 24.00 -0-", "16 US-OH -0- 300.00", "17 US-OH -0- 9.00"],
            amended.Schedules[0].Rows.Select(row => $"{row.Label.Split(' ')[0]} {row.Label.Split(' ')[^1]} {string.Join(' ', row.Amounts)}"));
    }

    [Fact]
    public void ACodeKeptOnlyFromNowOn_IsNoCorrection_ButAnotherPlaceIs()
    {
        PayrollFilingJurisdictionAmount District(string code, decimal wages)
            => new() { Jurisdiction = "US-OH-SCHOOLDISTRICT", LocalCode = code, Name = code is null ? "SCHOOLDISTRICT" : $"SCHOOLDISTRICT {code}", Wages = wages, Tax = wages / 100 };

        List<string> Correction(PayrollFilingJurisdictionAmount[] filed, PayrollFilingJurisdictionAmount[] amended)
        {
            var (before, now) = (Person("ana", "Ana Diaz", new() { ["1"] = 1000 }), Person("ana", "Ana Diaz", new() { ["1"] = 1000 }));

            (before.JurisdictionAmounts, now.JurisdictionAmounts) = (filed, amended);

            var filing = new PayrollFiling { People = [now] };

            _corrections.CorrectStatements(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2), new PayrollFiling { People = [before] }, filing);

            return [.. filing.Schedules.Where(schedule => schedule.Name == FederalCorrections.W2c).SelectMany(schedule => schedule.Rows).Select(row => string.Join(' ', row.Amounts))];
        }

        // Filed before the codes of places were kept: the two places together are the one filed.
        Assert.Empty(Correction([District(null, 1000)], [District("0203", 600), District("0204", 400)]));

        // The wages were of another district.
        Assert.Equal(["600.00 -0-", "6.00 -0-", "-0- 600.00", "-0- 6.00"], Correction([District("0203", 600)], [District("0204", 600)]));
    }

    [Fact]
    public async Task AnAmendedW2_IsPrintedAsAW2c_AndAnAmendedQuarterAsForm941X()
    {
        await using var site = await FederalReturnsTests.Site.CreateAsync(DepositSchedules.Monthly);

        await site.PayWagesAsync("lee", new DateOnly(2026, 2, 6), 5000);

        var quarter = await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2026, 1);
        var year = await site.PrepareAsync(UnitedStatesTaxForms.FormW2, 2026, 0);

        await FileAsync(site, quarter.ItemId, year.ItemId);

        // A pay of the quarter turns up later.
        await site.PayWagesAsync("lee", new DateOnly(2026, 3, 6), 1000);

        var (return941, statements) = (await AmendAsync(site, quarter.ItemId), await AmendAsync(site, year.ItemId));

        // 70.00 of income tax, 124.00 and 29.00.
        var correction = return941.Schedules.Single(schedule => schedule.Name == FederalCorrections.Form941X);

        Assert.Equal("223.00", correction.Rows[^1].Amounts[3]);
        Assert.Equal(return941.Boxes["12"] - quarter.Boxes["12"], decimal.Parse(correction.Rows[^1].Amounts[3], System.Globalization.CultureInfo.InvariantCulture));

        var person = Assert.Single(statements.People);
        var w2c = PayrollTaxStatementDocument.CorrectionFor(statements, person);

        Assert.Equal(["1", "2", "3", "4", "5", "6"], w2c.Rows.Select(row => row.Label.Split(' ')[0]));
        Assert.Equal(["5000.00", "6000.00"], w2c.Rows[0].Amounts);

        var texts = PayrollTaxStatementDocument.TextsFor(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.FormW2), person, new Employer());

        PayrollTaxStatementDocument.Correct(texts, w2c);

        Assert.Contains("W-2c", texts.Title, StringComparison.Ordinal);
        Assert.Equal(("5000.00", "6000.00"), (texts.Boxes[0].Text, texts.Boxes[1].Text));
        Assert.Contains("Previously reported", texts.Boxes[0].Label, StringComparison.Ordinal);

        // The first filing had no correction of its own.
        Assert.Empty(year.Schedules);
    }

    private static Task<bool> FileAsync(FederalReturnsTests.Site site, params string[] ids)
        => site.RunAsync(async services =>
        {
            foreach (var id in ids)
            {
                var filing = await services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(id);

                Assert.True((await services.GetRequiredService<IPayrollFilingService>().MarkFiledAsync(filing, new DateOnly(2027, 1, 20), null, FederalReturnsTests.Site.Filer)).Succeeded);
            }

            return true;
        });

    private static Task<PayrollFiling> AmendAsync(FederalReturnsTests.Site site, string id)
        => site.RunAsync(async services =>
        {
            var result = await services.GetRequiredService<IPayrollFilingService>().AmendAsync(await services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(id), FederalReturnsTests.Site.Filer);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Filing;
        });

    private static Dictionary<string, IList<string>> Correct(Dictionary<string, decimal> filed, Dictionary<string, decimal> correct)
    {
        var amended = new PayrollFiling { Form = UnitedStatesTaxForms.Form941, Year = 2026, Quarter = 1, Boxes = correct };

        _corrections.CorrectReturn(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941), new PayrollFiling { Boxes = filed }, amended);

        return Assert.Single(amended.Schedules).Rows.ToDictionary(row => row.Label.Split(' ')[0], row => row.Amounts);
    }

    private static PayrollFilingPerson Person(string id, string name, Dictionary<string, decimal> boxes, string occupation = null)
        => new() { StaffMemberId = id, ProfileId = "profile-" + id, Name = name, TaxIdHint = "6789", Boxes = boxes, Codes = occupation is null ? [] : new() { ["14b"] = occupation } };
}
