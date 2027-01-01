using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// The five federal payroll returns as the TaxBandits API 1.7.3 documents them: the lines, who signs, and when the taxes
/// were owed.
/// </summary>
public sealed class TaxBanditsReturnWriterTests
{
    private static readonly IStringLocalizer _localizer = new SourceTextLocalizerFactory().Create(typeof(TaxBanditsEFileFormat));

    [Fact]
    public void Form941_OfAMonthlyDepositor_HasItsLinesTheEmployerAndEachMonth()
    {
        // Arrange
        var filing = Filing(UnitedStatesTaxForms.Form941, 4, new()
        {
            ["1"] = 3, ["2"] = 30000, ["3"] = 3000.5m, ["5a"] = 30000, ["5a.tax"] = 3720, ["5c"] = 30000, ["5c.tax"] = 870, ["5e"] = 4590,
            ["6"] = 7590.5m, ["7"] = -0.02m, ["10"] = 7590.48m, ["12"] = 7590.48m, ["13"] = 5000, ["14"] = 2590.48m,
        }, "Monthly", ("10", "2500.00"), ("11", "2500.48"), ("12", "2590.00"));

        // Act
        var (record, problems) = Write(filing, new() { [TaxBanditsOptions.BalancePayment] = TaxBanditsChoices.Check });

        // Assert
        Assert.Empty(problems);

        var header = record["ReturnHeader"];
        var business = header["Business"];
        var form = record["ReturnData"]["Form941"];
        var deposits = record["ReturnData"]["DepositScheduleType"];

        Assert.Equal(("FORM941", "2026", "Q4"), ((string)header["ReturnType"], (string)header["TaxYr"], (string)header["Qtr"]));
        Assert.Equal(("Acme Holdings Inc", "Acme", "123456789", "7025551234"), ((string)business["BusinessNm"], (string)business["TradeNm"], (string)business["EINorSSN"], (string)business["Phone"]));

        // A reference would tie the employer to this number for good at TaxBandits, even after it is corrected.
        Assert.Null(business["PayerRef"]);
        Assert.Equal(("CORP", "PRESIDENT", "Pat Doe"), ((string)business["BusinessType"], (string)business["SigningAuthority"]["BusinessMemberType"], (string)business["SigningAuthority"]["Name"]));
        Assert.Equal(("NV", "89101"), ((string)business["USAddress"]["State"], (string)business["USAddress"]["ZipCd"]));
        Assert.Equal("ONLINE_SIGN_PIN", (string)header["SignatureDetails"]["SignatureType"]);
        Assert.Null(header["SignatureDetails"]["OnlineSignaturePIN"]);
        Assert.Equal((3, 30000m, 3000.5m, 3720m, 870m), ((int)form["EmployeeCnt"], (decimal)form["WagesAmt"], (decimal)form["FedIncomeTaxWHAmt"], (decimal)form["SocialSecurityTaxAmt_Col2"], (decimal)form["TaxOnMedicareWagesTipsAmt_Col2"]));
        Assert.Equal((-0.02m, 7590.48m, 2590.48m, 0m), ((decimal)form["CurrentQtrFractionsCentsAmt"], (decimal)form["TotTaxAfterAdjustmentAndNonRfdCr"], (decimal)form["BalanceDueAmt"], (decimal)form["OverpaidAmt"]));
        Assert.Equal(("CHECK_OR_MO", null), ((string)record["ReturnData"]["IRSPaymentType"], (string)form["OverPaymentRecoveryType"]));
        Assert.Equal(("MONTHLY", 2500m, 2500.48m, 2590m, 7590.48m), ((string)deposits["DepositorType"], (decimal)deposits["MonthlyDepositor"]["TaxLiabilityMonth1"], (decimal)deposits["MonthlyDepositor"]["TaxLiabilityMonth2"], (decimal)deposits["MonthlyDepositor"]["TaxLiabilityMonth3"], (decimal)deposits["TotalQuarterTaxLiabilityAmt"]));
    }

    [Fact]
    public void Form941_OfASemiweeklyDepositor_HasEachDay()
    {
        var filing = Filing(UnitedStatesTaxForms.Form941, 4, new() { ["2"] = 9000, ["12"] = 4000, ["13"] = 4100, ["15"] = 100 }, "941-B", ("2026-10-02", "1500.00"), ("2026-10-16", "1500.00"), (null, "3000.00"), ("2026-12-11", "1000.00"), (null, "1000.00"));

        var (record, problems) = Write(filing);

        Assert.Empty(problems);

        var deposits = record["ReturnData"]["DepositScheduleType"];
        var october = deposits["SemiWeeklyDepositor"]["ScheduleBMonth1Amt"].AsArray();

        Assert.Equal("SEMIWEEKLY", (string)deposits["DepositorType"]);
        Assert.Equal([("Day2", 1500m), ("Day16", 1500m)], october.Select(day => ((string)day["Day"], (decimal)day["Amt"])));
        Assert.Null(deposits["SemiWeeklyDepositor"]["ScheduleBMonth2Amt"]);
        Assert.Equal(1000m, (decimal)Assert.Single(deposits["SemiWeeklyDepositor"]["ScheduleBMonth3Amt"].AsArray())["Amt"]);
        Assert.Equal(4000m, (decimal)deposits["TotalQuarterTaxLiabilityAmt"]);
        Assert.Equal("APPLYTORETURN", (string)record["ReturnData"]["Form941"]["OverPaymentRecoveryType"]);
        Assert.Null(record["ReturnData"]["IRSPaymentType"]);
    }

    [Fact]
    public void Forms943And944_HaveTheirOwnLinesAndRecordsOfLiability()
    {
        var farm = Write(Filing(UnitedStatesTaxForms.Form943, 0, new() { ["1"] = 2, ["2"] = 20000, ["3"] = 2480, ["8"] = 600, ["13"] = 3660, ["14"] = 3660 }, "943-A", ("2026-03-06", "3660.00")));
        var small = Write(Filing(UnitedStatesTaxForms.Form944, 0, new() { ["1"] = 20000, ["2"] = 600, ["4a"] = 20000, ["4a.tax"] = 2480, ["9"] = 3660, ["10"] = 3660 }, "945-A", ("2026-03-06", "3660.00")));

        Assert.Empty(farm.Problems);
        Assert.Empty(small.Problems);

        var farmDeposits = farm.Record["ReturnData"]["DepositScheduleType"];
        var smallDeposits = small.Record["ReturnData"]["DepositScheduleType"];

        Assert.Equal((2, 20000m, 2480m, 600m), ((int)farm.Record["ReturnData"]["Form943"]["EmployeeCnt"], (decimal)farm.Record["ReturnData"]["Form943"]["SocialSecurityTaxCashWagesAmt"], (decimal)farm.Record["ReturnData"]["Form943"]["SocialSecurityTaxAmt"], (decimal)farm.Record["ReturnData"]["Form943"]["FedIncomeTaxWHAmt"]));
        Assert.Equal("6", (string)farmDeposits["SemiWeeklyDepositor"]["Form943AMarMonthAmt"][0]["Day"]);
        Assert.Equal(3660m, (decimal)farmDeposits["TotalTaxLiabilityWholeYearAmt"]);
        Assert.Equal((20000m, 2480m), ((decimal)small.Record["ReturnData"]["Form944"]["WagesAmt"], (decimal)small.Record["ReturnData"]["Form944"]["SocialSecurityTaxAmt_Col2"]));
        Assert.Equal("Day6", (string)smallDeposits["SemiWeeklyDepositor"]["Form945AMarMonthAmt"][0]["Day"]);
        Assert.Equal((3660m, 0m, 3660m), ((decimal)smallDeposits["SemiWeeklyDepositor"]["Form945AMarMonthTotAmt"], (decimal)smallDeposits["SemiWeeklyDepositor"]["Form945AAprMonthTotAmt"], (decimal)smallDeposits["TaxLiabilityTotalAmt"]));
        Assert.Null(farm.Record["ReturnHeader"]["Qtr"]);
    }

    [Fact]
    public void Form945_HasTheBackupWithholding_ItsBalanceAndEachDay()
    {
        var monthly = Write(Filing(UnitedStatesTaxForms.Form945, 0, new() { ["2"] = 4800, ["3"] = 4800, ["4"] = 4000, ["5"] = 800 }, "Monthly", ("3", "2400.00"), ("9", "2400.00")));
        var daily = Write(Filing(UnitedStatesTaxForms.Form945, 0, new() { ["2"] = 4800, ["3"] = 4800, ["4"] = 5000, ["6"] = 200 }, "945-A", ("2026-03-06", "2400.00"), ("2026-09-18", "2400.00")));
        var small = Write(Filing(UnitedStatesTaxForms.Form945, 0, new() { ["2"] = 240, ["3"] = 240, ["5"] = 240 }));

        Assert.Empty(monthly.Problems);
        Assert.Empty(daily.Problems);
        Assert.Empty(small.Problems);

        var form = monthly.Record["ReturnData"]["Form945"];
        var days = daily.Record["ReturnData"]["DepositScheduleType"];

        Assert.Equal("FORM945", (string)monthly.Record["ReturnHeader"]["ReturnType"]);
        Assert.Equal((0m, 4800m, 4800m, 4000m, 800m), ((decimal)form["FedIncomeTaxWHAmt"], (decimal)form["BackUpWHAmt"], (decimal)form["TotTax"], (decimal)form["TotTaxDepositAmt"], (decimal)form["BalanceDueAmt"]));
        Assert.Equal(("EFTPS", 2400m), ((string)monthly.Record["ReturnData"]["IRSPaymentType"], (decimal)monthly.Record["ReturnData"]["DepositScheduleType"]["MonthlyDepositor"]["SepTaxLiability"]));
        Assert.Equal((200m, "APPLYTORETURN"), ((decimal)daily.Record["ReturnData"]["Form945"]["OverpaidAmt"], (string)daily.Record["ReturnData"]["Form945"]["OverPaymentRecoveryType"]));
        Assert.Equal(("6", 2400m, 4800m), ((string)days["SemiWeeklyDepositor"]["Form945AMarMonthAmt"][0]["Day"], (decimal)days["SemiWeeklyDepositor"]["Form945AMarMonthTotAmt"], (decimal)days["TotalTaxLiabilityWholeYearAmt"]));

        // TaxBandits refuses a deposit schedule on a Form 945 below the limit.
        Assert.Null(small.Record["ReturnData"]["DepositScheduleType"]);
    }

    [Fact]
    public void Form940_ListsTheStatesOfScheduleA_WithTheirReductions()
    {
        var filing = Filing(UnitedStatesTaxForms.Form940, 0, new() { ["3"] = 21000, ["7"] = 21000, ["8"] = 126, ["11"] = 105, ["12"] = 231, ["13"] = 231 });

        filing.Schedules.Add(new PayrollFilingSchedule
        {
            Name = FutaCreditReductionSchedule.ScheduleName,
            Rows =
            [
                new PayrollFilingScheduleRow { Label = "CA", Amounts = ["7000.00", "0.015", "105.00"] },
                new PayrollFilingScheduleRow { Label = "NV", Amounts = [string.Empty, string.Empty, string.Empty] },
            ],
        });

        var (record, problems) = Write(filing);

        Assert.Empty(problems);

        var form = record["ReturnData"]["Form940"];

        Assert.Equal((true, true, null), ((bool)form["IsMultiState"], (bool)form["IsCreditReduction"], (string)form["OneStateCd"]));
        Assert.Equal((21000m, 105m, 231m), ((decimal)form["WagesAmt"], (decimal)form["TotCrdtRedAmt"], (decimal)form["FUTATaxAfterAdjAmt"]));
        Assert.Equal(
            [("CA", 7000m, 0.015m, 105m), ("NV", 0m, 0m, 0m)],
            record["ReturnData"]["ScheduleA"].AsArray().Select(row => ((string)row["StateCd"], (decimal)row["TotTaxableFUTAwagesAmt"], (decimal)row["CreditReductionRt"], (decimal)row["CreditReductionAmt"])));
        Assert.Null(record["ReturnHeader"]["BusinessStatusDetails"]);
    }

    [Fact]
    public void Form940_OfOneState_AsksForTheStateAndTheExemptPayments()
    {
        var filing = Filing(UnitedStatesTaxForms.Form940, 0, new() { ["3"] = 9000, ["4"] = 2000, ["7"] = 7000, ["8"] = 42, ["12"] = 42, ["14"] = 42 });

        var asked = Write(filing);
        var (record, problems) = Write(filing, new() { [TaxBanditsOptions.UnemploymentState] = "NV", [TaxBanditsOptions.ExemptPayments] = "IsFringeBenfs,IsDepCare" });

        Assert.Equal(2, asked.Problems.Count);
        Assert.Empty(problems);
        Assert.Equal(
            ("NV", false, true, false, true),
            ((string)record["ReturnData"]["Form940"]["OneStateCd"], (bool)record["ReturnData"]["Form940"]["IsMultiState"], (bool)record["ReturnData"]["Form940"]["IsFringeBenfs"], (bool)record["ReturnData"]["Form940"]["IsRetrmntOrPension"], (bool)record["ReturnData"]["Form940"]["IsDepCare"]));
        Assert.Equal("EFTPS", (string)record["ReturnData"]["IRSPaymentType"]);
    }

    [Fact]
    public void AReturnTheAgencyWouldRefuse_IsNotWritten_AndSaysWhy()
    {
        // The taxes by date don't add up to line 12, and a filing prepared earlier has rows without their day.
        var unequal = Write(Filing(UnitedStatesTaxForms.Form941, 4, new() { ["2"] = 9000, ["12"] = 4000 }, "Monthly", ("10", "3999.99")));
        var earlier = Write(Filing(UnitedStatesTaxForms.Form941, 4, new() { ["2"] = 9000, ["12"] = 4000 }, "Monthly", (null, "4000.00")));
        var bare = new List<string>();

        new TaxBanditsReturnWriter(Filing(UnitedStatesTaxForms.Form941, 4, new()), new Dictionary<string, string>(), bare, 2500m, _localizer).Write(new Employer { Name = "Bare", TaxId = "12-34" }, new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "RABBI" });

        Assert.Contains("line 12", Assert.Single(unequal.Problems), StringComparison.Ordinal);
        Assert.Contains(earlier.Problems, problem => problem.Contains("prepare it again", StringComparison.Ordinal));
        Assert.Equal(8, bare.Count);
    }

    [Theory]
    [InlineData("US-941", null, 2026, true)]
    [InlineData("us-944", null, 2026, true)]
    [InlineData("US-945", null, 2026, true)]
    [InlineData("US-W2", null, 2026, true)]
    [InlineData("US-W2", "another-filing", 2026, true)]
    [InlineData("US-1099NEC", "another-filing", 2026, false)]
    [InlineData("US-SD-21", null, 2026, false)]
    [InlineData("US-941", "original", 2026, true)]
    [InlineData("US-941", "original", 2023, false)]
    [InlineData("US-940", "original", 2026, false)]
    [InlineData("US-941", null, 2023, false)]
    public void OnlyItsFormsAndTheCorrectionsItTakes_GoThroughTaxBandits(string form, string amends, int year, bool expected)
        => Assert.Equal(expected, TaxBanditsForms.CanFile(new PayrollFiling { Form = form, AmendsId = amends, Year = year }));

    internal static Employer Employer()
        => new()
        {
            ItemId = "employer1",
            Name = "Acme",
            LegalName = "Acme Holdings Inc",
            TaxId = "12-3456789",
            SignatoryName = "Pat Doe",
            ContactName = "Pat Doe",
            ContactEmail = "pat@example.com",
            ContactPhone = "+1 (702) 555-1234",
            Address = new Address { Country = "US", Region = "NV", AddressLine1 = "1 Main St", City = "Las Vegas", PostalCode = "89101" },
        };

    private static PayrollFiling Filing(string form, int quarter, Dictionary<string, decimal> boxes, string schedule = null, params (string Key, string Amount)[] rows)
    {
        var filing = new PayrollFiling { Form = form, Year = 2026, Quarter = quarter, Boxes = boxes };

        if (schedule is not null)
        {
            filing.Schedules.Add(new PayrollFilingSchedule
            {
                Name = schedule,
                Rows = [.. rows.Select(row => new PayrollFilingScheduleRow { Label = "shown to people", Key = row.Key, Amounts = [row.Amount] })],
            });
        }

        return filing;
    }

    private static (JsonNode Record, IList<string> Problems) Write(PayrollFiling filing, Dictionary<string, string> choices = null)
    {
        var problems = new List<string>();
        var settings = new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT", Pin = "protected" };
        var body = new TaxBanditsReturnWriter(filing, choices ?? [], problems, 2500m, _localizer).Write(Employer(), settings);

        return (body.Single().Value.AsArray().Single(), problems);
    }
}
