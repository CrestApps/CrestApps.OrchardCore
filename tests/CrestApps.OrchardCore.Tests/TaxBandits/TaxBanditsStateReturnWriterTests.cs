using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// The states' withholding returns as the sandbox of TaxBandits took them, and what it refuses of one said before it is
/// sent.
/// </summary>
public sealed class TaxBanditsStateReturnWriterTests
{
    private static readonly IStringLocalizer _localizer = new SourceTextLocalizerFactory().Create(typeof(TaxBanditsEFileFormat));

    /// <summary>
    /// Gets the form, the employer's deposit schedule, the lines of the form and the body the sandbox took. Each of the
    /// three months had one pay day, the 15th, with 100 withheld.
    /// </summary>
    public static TheoryData<string, string, string, string> Returns => new()
    {
        { "US-AL-A1", DepositSchedules.Monthly, "2=2;3=300;4=200;8=100", """{ "FormA1": {"WHIdNum": "ACCOUNT", "IsFinalReturn": false, "IsChangeOfAddr": false, "NumOfEmp": 2, "TotTaxWH": 300, "TotTaxPaid": 200, "TotOverpaymentCrdt": 0, "IsOverpayment": false, "Penalty": 0, "Interest": 0, "BalanceDue": 100, "IsEmpOvertimeWagesExempt": false, "PaymentType": "EFT_Credit"} }""" },
        { "US-AL-A1", DepositSchedules.Monthly, "2=0", """{ "FormA1": {"WHIdNum": "ACCOUNT", "IsFinalReturn": false, "IsChangeOfAddr": false, "NumOfEmp": 0, "TotTaxWH": 0, "TotTaxPaid": 0, "TotOverpaymentCrdt": 0, "IsOverpayment": false, "Penalty": 0, "Interest": 0, "BalanceDue": 0, "IsEmpOvertimeWagesExempt": false} }""" },
        { "US-AZ-A1QRT", DepositSchedules.Monthly, "E=9000;F=2;A1=300;B1=100;B2=100;B3=100;B4=300;3.1=300;3.2=200;3.3=100", """{ "FormA1QRT": {"IsAmendedReturn": false, "IsChangeOfAddr": false, "IsFinalReturn": false, "IsFiledBySurvEmployer": false, "IsRecLocDiff": false, "IsSuccEmployer": false, "TotWages": 9000, "NumOfEmp": 2, "DepositSchType": "MONTHLY", "TotTaxLiab": 300, "MonthlyTaxLiab": {"TotMonth1Liab": 100, "TotMonth2Liab": 100, "TotMonth3Liab": 100, "TotTaxLiab": 300}, "TotTaxWH": 200, "TotWHDue": 100} }""" },
        { "US-AZ-A1QRT", DepositSchedules.Quarterly, "E=9000;F=2;A1=300;B1=100;B2=100;B3=100;B4=300;3.1=300;3.2=200;3.3=100", """{ "FormA1QRT": {"IsAmendedReturn": false, "IsChangeOfAddr": false, "IsFinalReturn": false, "IsFiledBySurvEmployer": false, "IsRecLocDiff": false, "IsSuccEmployer": false, "TotWages": 9000, "NumOfEmp": 2, "DepositSchType": "QUARTERLY", "TotTaxLiab": 300, "TotTaxWH": 200, "TotWHDue": 100} }""" },
        { "US-AZ-A1QRT", DepositSchedules.SemiWeekly, "E=9000;F=2;A1=300;B1=100;B2=100;B3=100;B4=300;3.1=300;3.2=200;3.3=100", """{ "FormA1QRT": {"IsAmendedReturn": false, "IsChangeOfAddr": false, "IsFinalReturn": false, "IsFiledBySurvEmployer": false, "IsRecLocDiff": false, "IsSuccEmployer": false, "TotWages": 9000, "NumOfEmp": 2, "DepositSchType": "SEMI_WEEKLY", "TotTaxLiab": 300, "MonthlyTaxLiab": {"TotMonth1Liab": 100, "TotMonth2Liab": 100, "TotMonth3Liab": 100, "TotTaxLiab": 300}, "TotTaxWH": 200, "TotWHDue": 100, "SemiWeeklyOrNxtDayTaxLiab": {"Month1TaxLiab": [{"Day": "15", "Amt": 100}], "Month2TaxLiab": [{"Day": "15", "Amt": 100}], "Month3TaxLiab": [{"Day": "15", "Amt": 100}], "TotMonth1Liab": 100, "TotMonth2Liab": 100, "TotMonth3Liab": 100}} }""" },
        { "US-CT-CT941", DepositSchedules.Monthly, "1=9000;2=9000;3=300;5=200;6=200;7=100;8a=10;8=10;11=110;S2.7A=100;S2.7B=100;S2.7C=100;S2.8=300", """{ "FormCT941": {"WHIdNum": "ACCOUNT", "IsNoPayroll": false, "TotWages": 9000, "TotCTWages": 9000, "TotTaxWH": 300, "Overpayment": 0, "TotTaxPaid": 200, "TotPayment": 200, "TotWHDue": 100, "Penalty": 10, "Interest": 0, "TotPenaltyInterest": 10, "Credit": 0, "Refund": 0, "BalanceDue": 110, "PayPeriod": [{"PayDate": "07/15/2026", "Month1Amt": 100}, {"PayDate": "08/15/2026", "Month2Amt": 100}, {"PayDate": "09/15/2026", "Month3Amt": 100}], "TotMonth1TaxLiab": 100, "TotMonth2TaxLiab": 100, "TotMonth3TaxLiab": 100, "TotTaxLiab": 300} }""" },
        { "US-DC-FR900Q", DepositSchedules.Quarterly, "1=300;2=200;3=100", """{ "FormFR900Q": {"WHIdNum": "ACCOUNT", "IsBusinessClosed": false, "IsDiffMailAddr": false, "TotTaxWH": 300, "IsMonthlyPayer": false, "TotTaxPaid": 200, "TotWHDue": 100, "Overpayment": 0, "IsThirdPartyDesignee": false} }""" },
        { "US-DC-FR900Q", DepositSchedules.Monthly, "1=300;2=200;3=100", """{ "FormFR900Q": {"WHIdNum": "ACCOUNT", "IsBusinessClosed": false, "IsDiffMailAddr": false, "TotTaxWH": 300, "IsMonthlyPayer": true, "TotTaxPaid": 200, "TotWHDue": 100, "Overpayment": 0, "IsThirdPartyDesignee": false, "Month1TaxWH": 100, "Month2TaxWH": 100, "Month3TaxWH": 100} }""" },
        { "US-DC-FR900Q", DepositSchedules.Quarterly, "1=300;2=400;4=100", """{ "FormFR900Q": {"WHIdNum": "ACCOUNT", "IsBusinessClosed": false, "IsDiffMailAddr": false, "TotTaxWH": 300, "IsMonthlyPayer": false, "TotTaxPaid": 400, "TotWHDue": 0, "Overpayment": 100, "IsThirdPartyDesignee": false, "OverPaymentRecoveryType": "REFUND"} }""" },
        { "US-GA-G7", DepositSchedules.Monthly, "B1=100;B2=100;B3=100;B=300;D=300;E=300", """{ "FormG7M": {"DepositSchTyp": "MONTHLY", "WHIdNum": "ACCOUNT", "IsAmendedReturn": false, "AdjDesc": "None", "Month1Tax": {"TotTaxWH": 100, "TaxAdj": 0, "TaxDue": 100, "TaxPaid": 100}, "Month2Tax": {"TotTaxWH": 100, "TaxAdj": 0, "TaxDue": 100, "TaxPaid": 100}, "Month3Tax": {"TotTaxWH": 100, "TaxAdj": 0, "TaxDue": 100, "TaxPaid": 100}, "QuarterlyTot": 300, "TotTaxPaid": 300} }""" },
        { "US-GA-G7", DepositSchedules.SemiWeekly, "B1=100;B2=100;B3=100;B=300;D=300;E=300", """{ "FormG7M": {"DepositSchTyp": "SEMI_WEEKLY", "WHIdNum": "ACCOUNT", "IsAmendedReturn": false, "AdjDesc": "None", "Month1Tax": {"TotTaxWH": 100, "TaxAdj": 0, "TaxDue": 100, "TaxPaid": 100}, "Month2Tax": {"TotTaxWH": 100, "TaxAdj": 0, "TaxDue": 100, "TaxPaid": 100}, "Month3Tax": {"TotTaxWH": 100, "TaxAdj": 0, "TaxDue": 100, "TaxPaid": 100}, "QuarterlyTot": 300, "TotTaxPaid": 300, "SemiWeeklyDepositor": {"Month1TaxLiab": [{"Day": "15", "Amt": 100}], "Month2TaxLiab": [{"Day": "15", "Amt": 100}], "Month3TaxLiab": [{"Day": "15", "Amt": 100}], "TotMonth1TaxLiab": 100, "TotMonth2TaxLiab": 100, "TotMonth3TaxLiab": 100, "TotTaxLiab": 300}} }""" },
        { "US-GA-G7", DepositSchedules.Quarterly, "B1=100;B2=100;B3=100;B=300;C=-50;D=250;E=200", """{ "FormG7Q": {"WHIdNum": "ACCOUNT", "IsAmendedReturn": false, "TotTaxWH": 300, "TaxAdj": -50, "TotWHDue": 250, "TotTaxPaid": 200, "AdjDesc": "Typed wrong in June"} }""" },
        { "US-IA-44095", DepositSchedules.Monthly, "1=300;2=200;4=100;7=100;Month.1=100;Month.2=100;Month.3=100", """{ "FormIA44095": {"WHIdNumber": "ACCOUNT", "IsChangeOfAddress": false, "IsNoWageReported": false, "DepositScheduleType": "MONTHLY", "TotalTaxWithheld": 300, "DepositsOrOverpayments": 200, "TotalCreditAmount": 0, "MonthlyDeposit": {"Month1TaxLiability": 100, "Month2TaxLiability": 100, "Month3TaxLiability": 100}, "BalanceDue": 100, "Penalty": 0, "Interest": 0, "TotalDue": 100, "TotalTaxLiability": 300} }""" },
        { "US-IA-44095", DepositSchedules.Quarterly, "1=300;2=400;4=-100;7=-100;8=100", """{ "FormIA44095": {"WHIdNumber": "ACCOUNT", "IsChangeOfAddress": false, "IsNoWageReported": false, "DepositScheduleType": "QUARTERLY", "TotalTaxWithheld": 300, "DepositsOrOverpayments": 400, "TotalCreditAmount": 0, "BalanceDue": -100, "Penalty": 0, "Interest": 0, "TotalDue": -100, "TotalTaxLiability": 300} }""" },
        { "US-MN-Quarter", DepositSchedules.Monthly, "1=9000;2=2;3=300;4=400;5=-100", """{ "MNWHReport": {"FilingFrequency": "QUARTERLY", "WHIdNumber": "ACCOUNT", "IsNoWageReported": false, "NumberOfEmployees": 2, "TotalGrossWages": 9000, "TotalTaxWithheld": 300, "TotalTaxPaid": 400, "TotalWithheldDue": -100, "WithheldTaxLiability": [{"Date": "07/15/2026", "Amount": 100}, {"Date": "08/15/2026", "Amount": 100}, {"Date": "09/15/2026", "Amount": 100}], "OverPaymentRecoveryType": "REFUND"} }""" },
        { "US-NC-NC3", DepositSchedules.Monthly, "1=100;2=100;3=100;4=100;5=100;6=100;7=100;8=100;9=100;10=100;11=100;12=100;13=1200;14=1300;16=1200;17=1300;19=100;23=100", """{ "FormNC3": {"WHIdNum": "ACCOUNT", "TaxWHDetails": {"Jan": 100, "Feb": 100, "Mar": 100, "Apr": 100, "May": 100, "Jun": 100, "Jul": 100, "Aug": 100, "Sep": 100, "Oct": 100, "Nov": 100, "Dec": 100}, "TotTaxWH": 1200, "TaxWH2": 1300, "TaxWH1099": 0, "TotTaxWHRep": 1200, "TotTaxRep": 1300, "Overpayment": 0, "TaxAdj": 100, "Interest": 0, "Penalty": {"LateFilingPenalty": 0, "LatePenPenalty": 0, "TotPenalties": 0}, "Refund": 0, "BalanceDue": 100} }""" },
        { "US-OK-Quarter", DepositSchedules.Monthly, "A=2;B=9000;C=300", """{ "FormWTH10001": {"WHIdNum": "ACCOUNT", "IsFinalReturn": false, "IsChangeOfAddr": false, "NumOfEmp": 2, "TotWages": 9000, "TotTaxWH": 300, "Interest": 0, "Penalty": 0, "BalanceDue": 300} }""" },
        { "US-PA-W3", DepositSchedules.Quarterly, "Compensation=9000;WithholdingTax=300;Deposits=400", """{ "FormW3R": {"WHIdNum": "ACCOUNT", "DepositSchTyp": "QUARTERLY", "TotWages": 9000, "TotTaxWH": 300, "TotTaxPaid": 400, "Overpayment": 100, "BalanceDue": 0, "TotTaxLiab": 300} }""" },
        { "US-PA-W3", DepositSchedules.Monthly, "Compensation=9000;WithholdingTax=300;Deposits=200;Payment=100", """{ "FormW3R": {"WHIdNum": "ACCOUNT", "DepositSchTyp": "MONTHLY", "TotWages": 9000, "TotTaxWH": 300, "TotTaxPaid": 200, "Overpayment": 0, "BalanceDue": 100, "TotTaxLiab": 300, "MonthlyTaxLiab": {"TotMonth1TaxLiab": 100, "TotMonth2TaxLiab": 100, "TotMonth3TaxLiab": 100}} }""" },
        { "US-SC-WH1605", DepositSchedules.Monthly, "1=300;2=400;3=100", """{ "FormSC1605": {"IsChangeOfAddr": false, "WHIdNum": "ACCOUNT", "TotTaxWH": 300, "TotTaxPaid": 400, "Refund": 100, "TotWHDue": 0, "Penalty": 0, "Interest": 0, "TotPenaltyInterest": 0, "BalanceDue": 0} }""" },
        { "US-SC-WH1606", DepositSchedules.Monthly, "1=300;2=200;4=100;6=100;7.1=300;7.2=300;7.3=300;7.4=300;7=1200;8=1200;9=36000;10=2", """{ "FormSC1606": {"IsChangeOfAddr": false, "WHIdNum": "ACCOUNT", "TotTaxWH": 300, "TotTaxPaid": 200, "Refund": 0, "TotWHDue": 100, "Penalty": 0, "Interest": 0, "TotPenaltyInterest": 0, "BalanceDue": 100, "JanToMar": 300, "AprToJun": 300, "JulToSep": 300, "OctToDec": 300, "QtrTotTaxWH": 1200, "FormW2TaxWH": 1200, "FormW2GTaxWH": 0, "Form1099TaxWH": 0, "RepTotTaxWH": 1200, "TotSCIncome": 36000, "NumOfFormsSubmitted": 2} }""" },
        { "US-VA-VA5", DepositSchedules.Monthly, "1=300;2=-50;3=250;6=250", """{ "FormVA5Q": {"WHIdNum": "ACCOUNT", "TotTaxWH": 300, "TaxAdj": -50, "IsOverpayment": true, "IsUnderpayment": false, "TotTaxAdj": 250, "Penalty": 0, "Interest": 0, "BalanceDue": 250} }""" },
        { "US-VT-WHT436", DepositSchedules.Quarterly, "A=2;1=9000;2=300;5=300;7=9000;8=39.6;9=9.89;13=339.6;14=339.6", """{ "FormWHT436": {"WHIdNum": "ACCOUNT", "NumOfEmp": {"NumofFullTimeEmp": 2, "NumofPartTimeEmp": 0}, "TotWages": 9000, "TotTaxWH": 300, "NonWagePayment": 0, "NonWageTaxWH": 0, "TotPayment": 300, "IsNoChildCareContrib": false, "ChildCareWages": 9000, "ContribDue": 39.6, "EmployeeChildCare": 9.89, "IsNoHealthCareContrib": true, "AdjFTE": 0, "TotHealthCareDue": 0, "TotWHDue": 339.6, "TotTaxPaid": 339.6, "Refund": 0, "BalanceDue": 0} }""" },
    };

    [Theory]
    [MemberData(nameof(Returns))]
    public void AReturn_IsTheOneTheSandboxTook(string form, string schedule, string lines, string expected)
    {
        var (record, problems) = Write(form, schedule, lines, new() { [TaxBanditsOptions.Overpayment] = TaxBanditsChoices.Refund, [TaxBanditsOptions.Explanation] = "Typed wrong in June" });
        var data = record["ReturnData"].AsObject();

        Assert.Empty(problems);
        Assert.Equal(Plain(JsonNode.Parse(expected)), Plain(data));
    }

    [Fact]
    public void TheEmployer_IsWrittenTheNewerWay_WithoutAPin()
    {
        var (record, problems) = Write("US-SC-WH1606", DepositSchedules.Quarterly, "1=0");
        var business = record["ReturnHeader"]["Business"];

        // A yearly return goes with the last quarter.
        Assert.Empty(problems);
        Assert.Equal(("Q4", "2026"), ((string)record["ReturnHeader"]["Qtr"], (string)record["ReturnHeader"]["TaxYear"]));
        Assert.Equal(("EIN", "123456789", "Acme Holdings Inc"), ((string)business["TINDetails"]["TINType"], (string)business["TINDetails"]["TIN"], (string)business["BusinessNm"]));
        Assert.Equal(("NV", "89101", "US"), ((string)business["Address"]["ProvinceOrState"], (string)business["Address"]["ZipCd"], (string)business["Address"]["Country"]));
        Assert.Equal(("Pat", "Doe", "7025551234", "pat@example.com"), ((string)business["ContactDetails"]["FirstNm"], (string)business["ContactDetails"]["LastNm"], (string)business["ContactDetails"]["Phone"], (string)business["ContactDetails"]["Email"]));
        Assert.Equal(("Pat", "Doe", "PRESIDENT"), ((string)business["SigningAuthority"]["FirstNm"], (string)business["SigningAuthority"]["LastNm"], (string)business["SigningAuthority"]["BusinessMemberType"]));
    }

    [Theory]
    [InlineData("US-AL-A1", DepositSchedules.Monthly, "3=300;4=400;8=-100", "overpayment")]
    [InlineData("US-AL-A1", DepositSchedules.Monthly, "3=300;5=50;8=250", "Line 5")]
    [InlineData("US-AZ-A1QRT", DepositSchedules.Annual, "3.1=300;3.3=300", "deposit schedule")]
    [InlineData("US-CT-CT941", DepositSchedules.Monthly, "1=0;3=0", "without wages")]
    [InlineData("US-GA-G7", DepositSchedules.Monthly, "B=300;C=10;E=300", "Line C")]
    [InlineData("US-GA-G7", DepositSchedules.Quarterly, "B=300;C=10;E=300", "say what it corrects")]
    [InlineData("US-GA-G7", DepositSchedules.Monthly, "B=300;E=200", "record the missing deposits")]
    [InlineData("US-IA-44095", DepositSchedules.Monthly, "1=300;3=20", "Line 3")]
    [InlineData("US-IA-44095", DepositSchedules.TwiceMonthly, "1=300", "deposit schedule")]
    [InlineData("US-ME-941ME", DepositSchedules.Quarterly, "1=300;2a=300;2c=300;5=300;6=300", "Line 2a")]
    [InlineData("US-MN-Quarter", DepositSchedules.Monthly, "3=310", "Prepare the form again")]
    [InlineData("US-NC-NC3", DepositSchedules.Monthly, "13=1200;17=1100;18=100", "overpayment")]
    [InlineData("US-PA-W3", DepositSchedules.SemiWeekly, "WithholdingTax=300", "deposit schedule")]
    [InlineData("US-PA-W3", DepositSchedules.TwiceMonthly, "WithholdingTax=300", "each half of each month")]
    [InlineData("US-SC-WH1605", DepositSchedules.Monthly, "1=300;5=10", "Line 5")]
    [InlineData("US-VT-WHT436", DepositSchedules.Quarterly, "8=39.6;9=9.9", "a quarter")]
    public void WhatTaxBanditsRefuses_IsSaidBefore(string form, string schedule, string lines, string problem)
        => Assert.Contains(Write(form, schedule, lines).Problems, said => said.Contains(problem, StringComparison.Ordinal));

    [Fact]
    public void AStateWithoutAnAccount_AsksForIt()
    {
        var employer = Employer();

        employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "US-OK", AccountId = "ui", Categories = [IncomeTaxCategories.Unemployment] }];

        Assert.Contains(Write("US-OK-Quarter", DepositSchedules.Quarterly, "C=1", employer: employer).Problems, problem => problem.Contains("US-OK", StringComparison.Ordinal));
    }

    [Fact]
    public void Connecticut_GetsWholeDollarsThatAddUp()
    {
        // Each day alone rounds to 100, and the form's line 3 says 301.
        var detail = Detail(DepositSchedules.Monthly, 100.4m);
        var (record, problems) = Write("US-CT-CT941", DepositSchedules.Monthly, "1=9000;2=9000;3=301;7=301;11=301", detail: detail);
        var form = record["ReturnData"]["FormCT941"];

        Assert.Empty(problems);
        Assert.Equal([100m, 101m, 100m], form["PayPeriod"].AsArray().Select((day, index) => (decimal)day[$"Month{index + 1}Amt"]));
        Assert.Equal((100m, 101m, 100m, 301m), ((decimal)form["TotMonth1TaxLiab"], (decimal)form["TotMonth2TaxLiab"], (decimal)form["TotMonth3TaxLiab"], (decimal)form["TotTaxLiab"]));
    }

    [Fact]
    public void Pennsylvania_GetsEachHalfMonth()
    {
        var detail = new TaxBanditsStateDetail { Schedule = DepositSchedules.TwiceMonthly, Days = [.. Enumerable.Range(7, 3).SelectMany(month => new[] { (new DateOnly(2026, month, 15), 60m), (new DateOnly(2026, month, 16), 40m) })] };
        var (record, problems) = Write("US-PA-W3", DepositSchedules.TwiceMonthly, "WithholdingTax=300;Payment=300", detail: detail);
        var form = record["ReturnData"]["FormW3R"];

        Assert.Empty(problems);
        Assert.Equal(("SEMI_MONTHLY", 60m, 40m), ((string)form["DepositSchTyp"], (decimal)form["SemiMonthlyTaxLiab"]["Month2FHTaxLiab"], (decimal)form["SemiMonthlyTaxLiab"]["Month2SHTaxLiab"]));
    }

    [Fact]
    public void Vermont_CountsWhoWorksPartTime()
    {
        var detail = new TaxBanditsStateDetail { Schedule = DepositSchedules.Quarterly, PartTime = 1 };
        var count = Write("US-VT-WHT436", DepositSchedules.Quarterly, "A=3", detail: detail).Record["ReturnData"]["FormWHT436"]["NumOfEmp"];

        Assert.Equal((2, 1), ((int)count["NumofFullTimeEmp"], (int)count["NumofPartTimeEmp"]));
    }

    [Fact]
    public void NewYork_HasTheInsuranceTheTaxAndEachEmployee()
    {
        // Arrange
        var profile = Profile("NY");
        var detail = new TaxBanditsStateDetail
        {
            Schedule = DepositSchedules.WithinFiveDays,
            UnemploymentRate = 3.4m,
            People =
            [
                new TaxBanditsStatePerson(profile, "Ann Smith") { InsuredWages = 4000, TaxableWages = 2000, FederalWages = 4000, Tax = 200, CityTax = 100 },
                new TaxBanditsStatePerson(null, "Bob Away"),
            ],
        };

        // Act
        var (record, problems) = Write("US-NY-NYS45", null, "a=1;b=1;c=1;1=4000;2=2000;3=2000;4=68;5=1.5;6=69.5;8=69.5;9=100;11=30.5;13=300;15=400;17=400;19=400;21=100;22=0;23h=200;23i=100;24=300", new() { [TaxBanditsOptions.Overpayment] = TaxBanditsChoices.Refund }, detail);
        var form = record["ReturnData"]["FormNYS45"];

        // Assert
        Assert.Empty(problems);
        Assert.Equal(("2026", "Pat Doe"), ((string)record["ReturnHeader"]["TaxYr"], (string)record["ReturnHeader"]["Business"]["SigningAuthority"]["Name"]));
        Assert.Equal(("3.4", 69.5m, 100m, -30.5m, true), ((string)form["UIDetails"]["UITaxRate"], (decimal)form["UIDetails"]["BalanceDue"], (decimal)form["UIDetails"]["Overpayment"], (decimal)form["UIDetails"]["UITotDue"], (bool)form["UIDetails"]["IsLiabRefund"]));
        Assert.Equal((-100m, "REFUND", 0m), ((decimal)form["WHDetails"]["BalanceDue"], (string)form["WHDetails"]["OverPaymentRecoveryType"], (decimal)form["TotTaxDue"]));

        var employee = Assert.Single(form["EmployeeDetails"].AsArray());

        Assert.Equal(("ann", "Ann", "Smith", null), ((string)employee["EmpSequenceId"], (string)employee["FirstNm"], (string)employee["LastNm"], (string)employee["SSN"]));
        Assert.Equal((4000m, 2000m, 2000m, 200m, 100m, 0m), ((decimal)employee["UIGrossWages"], (decimal)employee["UIExcessWages"], (decimal)employee["UITaxableWages"], (decimal)employee["NYSWH"], (decimal)employee["NYCWH"], (decimal)employee["YonkersWH"]));
    }

    [Fact]
    public void AnEmployeeWithoutAProfile_IsNamed()
    {
        var detail = new TaxBanditsStateDetail { Schedule = DepositSchedules.Quarterly, People = [new TaxBanditsStatePerson(null, "Bob Gone") { Tax = 300 }] };

        Assert.Contains(Write("US-ME-941ME", DepositSchedules.Quarterly, "1=300;3a=300;6=300", detail: detail).Problems, problem => problem.StartsWith("Bob Gone", StringComparison.Ordinal));
    }

    internal static EmployeePayProfile Profile(string state)
        => new() { ItemId = "ann", HomeAddress = new Address { Country = "US", Region = state, AddressLine1 = "1 Main St", City = "Town", PostalCode = "04330" } };

    private static (JsonNode Record, IList<string> Problems) Write(string form, string schedule, string lines, Dictionary<string, string> choices = null, TaxBanditsStateDetail detail = null, Employer employer = null)
    {
        var problems = new List<string>();
        var filing = new PayrollFiling
        {
            Form = form,
            Year = 2026,
            Quarter = form is "US-NC-NC3" or "US-SC-WH1606" ? 0 : 3,
            Boxes = lines.Split(';').Select(line => line.Split('=')).ToDictionary(line => line[0], line => decimal.Parse(line[1], CultureInfo.InvariantCulture), StringComparer.Ordinal),
        };

        detail ??= Detail(schedule, 100);
        employer ??= Employer();

        TaxBanditsStateFormWriter writer = form is "US-ME-941ME" or "US-NY-NYS45"
            ? new TaxBanditsStatePeopleWriter(filing, employer, detail, choices, problems, _localizer)
            : new TaxBanditsStateReturnWriter(filing, employer, detail, choices, problems, _localizer);

        return (writer.Write().Single().Value.AsArray().Single(), problems);
    }

    private static Employer Employer()
    {
        var employer = TaxBanditsReturnWriterTests.Employer();

        employer.Put(new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT" });
        employer.Registrations = [.. new[] { "AL", "AZ", "CT", "DC", "GA", "IA", "ME", "MN", "NC", "NY", "OK", "PA", "SC", "VA", "VT" }.Select(state => new EmployerTaxRegistration { Jurisdiction = $"US-{state}", AccountId = "ACCOUNT" })];

        return employer;
    }

    private static TaxBanditsStateDetail Detail(string schedule, decimal amount)
        => new()
        {
            Schedule = schedule,
            Days = [.. Enumerable.Range(7, 3).Select(month => (new DateOnly(2026, month, 15), amount))],
            Deposits = [.. Enumerable.Range(7, 3).Select(month => new TaxDeposit { PeriodStart = new DateOnly(2026, month, 1), PeriodEnd = new DateOnly(2026, month, 28), Amount = amount })],
            People = [new TaxBanditsStatePerson(Profile("ME"), "Ann Smith") { Tax = 3 * amount }],
        };

    // One line a value, by name, without the empty ones and with amounts written one way.
    private static List<string> Plain(JsonNode node, string path = "")
        => node switch
        {
            null => [],
            JsonObject value => [.. value.SelectMany(pair => Plain(pair.Value, $"{path}/{pair.Key}")).Order(StringComparer.Ordinal)],
            JsonArray list => [.. list.SelectMany((entry, index) => Plain(entry, $"{path}/{index}")).Order(StringComparer.Ordinal)],
            _ => [$"{path}={(decimal.TryParse(node.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount.ToString("0.00", CultureInfo.InvariantCulture) : node.ToString())}"],
        };
}
