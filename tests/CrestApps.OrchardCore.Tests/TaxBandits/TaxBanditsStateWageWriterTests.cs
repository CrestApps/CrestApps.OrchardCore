using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// The states' unemployment returns as the sandbox of TaxBandits took them, and what it refuses of one said before it is
/// sent.
/// </summary>
public sealed class TaxBanditsStateWageWriterTests
{
    private const string Ann = """ "EmployeeSequenceId": "ann", "FirstNm": "Ann", "LastNm": "Smith" """;
    private const string Here = """ "Address": {"Address1": "1 Main St", "City": "Town", "ProvinceOrState": "STATE", "ZipCd": "04330", "Country": "US"} """;

    /// <summary>
    /// Gets the form, its lines, the employer's rate and the body the sandbox took. Ann earned 9000, of which 7000 counted,
    /// worked 450 hours at 20 and was paid in each month.
    /// </summary>
    public static TheoryData<string, string, decimal, string> Returns => new()
    {
        { "US-AK-TQ01C", "1.1=1;1.2=1;1.3=1;2=9000;3=2000;4=7000;5=70;6=35;7=105;16=9000", 1, $$"""{ "FormTQ01C": {"UIIdNum": "ACCOUNT", "IsNoWageRptd": false, "IsOutOfStateWages": false, "TotGrossWages": 9000, "TotTaxableWages": 7000, "TotExcessWages": 2000, "UITaxRate": 1, "UITaxDue": 70, "EmpUITaxDue": 35, "TotUITaxDue": 105, "TaxPaid": 0, "NumOfEmp": {"TotMonth1Emp": 1, "TotMonth2Emp": 1, "TotMonth3Emp": 1}, "EmpDetails": [{ {{Ann}}, {{Here}}, "GrossWages": 9000, "OccupationCd": "43-3031", "GeogrCd": "31"}]} }""" },
        { "US-CA-DE9", "A=9000;B=7000;C=9000;D=238;E=7;F=117;G=300;H=662;I=424;J=238", 3.4m, $$"""{ "FormDE9": {"AccNum": "ACCOUNT", "IsNoWageRptd": false, "IsFinalReturn": false, "TotGrossWages": 9000, "UITaxRate": "3.4", "TotTaxableWages": 7000, "UITaxDue": 238, "ETTTaxDue": 7, "SDITaxableWages": 9000, "SDITaxDue": 117, "PITWH": 300, "TotTaxDue": 662, "TotTaxPaid": 424, "BalanceDue": 238, "NumOfEmp": {"TotMonth1Emp": 1, "TotMonth2Emp": 1, "TotMonth3Emp": 1}, "EmpDetails": [{ {{Ann}}, "WageCode": "S", "TotalWages": 9000, "PITWages": 9000, "PITTaxWH": 300}]} }""" },
        { "US-FL-RT6", "1.1=1;1.2=1;1.3=1;2=9000;3=2000;4=7000;5=189;6=10;7=5;9a=204", 2.7m, $$"""{ "FormRT6": {"IsDiffMailAddr": false, "UIIdNum": "ACCOUNT", "IsFinalReturn": false, "NumOfEmp": {"TotMonth1Emp": 1, "TotMonth2Emp": 1, "TotMonth3Emp": 1}, "TotGrossWages": 9000, "TotExcessWages": 2000, "TotTaxableWages": 7000, "UITaxRate": "2.7", "UITaxDue": 189, "Penalty": 10, "Interest": 5, "TotUIDue": 204, "IsSoleHHEmpOnly": false, "IsOutOfStateWages": false, "FLEmpDetails": [{ {{Ann}}, "Suffix": "", {{Here}}, "FLGrossWages": 9000, "FLTaxableWages": 7000, "EduEmpWages": 0}]} }""" },
        { "US-IL-UI340", "1.1=1;1.2=1;1.3=1;2=9000;3=2000;4=7000;5A=70;6A=5;6B=5;6C=10;6D=20;7=70", 1, $$"""{ "FormIL340": {"IsFinalReturn": false, "IsNoWageRptd": false, "UIIdNum": "ACCOUNT", "EmployerTaxType": "TAXABLE_EMPLOYER", "TotGrossWages": 9000, "TotExcessWages": 2000, "TotTaxableWages": 7000, "UITaxRate": 1, "UITaxDue": 70, "Interest": 5, "LateFilingPenalty": 5, "Underpayment": 10, "Overpayment": 20, "TotUIDue": 70, "NumOfEmp": {"TotMonth1Emp": 1, "TotMonth2Emp": 1, "TotMonth3Emp": 1}, "EmpDetails": [{ {{Ann}}, "GrossWages": 9000, {{Here}} }]} }""" },
        { "US-ME-UC1", "1.1=1;1.2=1;1.3=1;3=9000;4=2000;5=7000;6a=1;6b=70;7a=0.14;7b=9.8;7c=0.17;7d=11.9;8=91.7", 1, $$"""{ "FormMEUC1": {"UIIdNumber": "ACCOUNT", "UITaxRate": 1, "PayrollLicenseNumber": "ANS1983", "IsNoWageReported": false, "NumberOfEmployees": {"TotalMonth1Employees": 1, "TotalMonth2Employees": 1, "TotalMonth3Employees": 1}, "TotalGrossWages": 9000, "TotalTaxableWages": 7000, "TotalExcessWages": 2000, "UITaxDue": 70, "CSSFRate": 0.14, "UPAFRate": 0.17, "CSSFDue": 9.8, "UPAFDue": 11.9, "TotUITaxDue": 91.7, "EmployeeDetails": [{ {{Ann}}, {{Here}}, "GrossWages": 9000, "TaxableWages": 7000, "ExcessWages": 2000, "IsMonth1": true, "IsMonth2": true, "IsMonth3": true}]} }""" },
        { "US-PA-UC2", "1.1=1;1.2=1;1.3=1;2=9000;3=6.3;4=7000;5=189;6=195.3;7=5;8=10;9=210.3", 2.7m, $$"""{ "FormUC2": {"UIIdNumber": "ACCOUNT", "UITaxRate": "2.7", "IsNoWageReported": false, "NumberOfEmployees": {"TotalMonth1Employees": 1, "TotalMonth2Employees": 1, "TotalMonth3Employees": 1}, "TotalGrossWages": 9000, "EmployeeUITaxDue": "6.30", "TotalTaxableWages": 7000, "EmployerUITaxDue": "189.00", "UITaxDue": 195.3, "Interest": 5, "Penalty": 10, "TotalUITaxDue": 210.3, "EmployeeDetails": [{ {{Ann}}, "GrossWages": 9000, "TaxableWages": 7000, "ExcessWages": 2000, "NumberOfCreditWeeks": 13}]} }""" },
        { "US-VT-C101", "8.1=1;8.2=1;8.3=1;10=9000;11=2000;12=7000;13=70;14=100;15=0", 1, $$"""{ "FormC101": {"UIIdNumber": "ACCOUNT", "UITaxRate": "1", "IsNoWageReported": false, "IsNoEmployee": false, "IsOwnershipChanges": false, "IsPermanentlyClosed": false, "IsPayrollProviderChanged": false, "NumberOfEmployees": {"TotalMonth1Employees": 1, "TotalMonth2Employees": 1, "TotalMonth3Employees": 1}, "TotalGrossWages": 9000, "TotalTaxableWages": 7000, "TotalExcessWages": 2000, "UITaxDue": 70, "CreditAmount": 100, "TotalUITaxDue": 0, "EmployeeDetails": [{ {{Ann}}, "GrossWages": 9000, "Gender": "Female", "EmploymentType": "Hourly", "HourlyRate": 20, "NumberOfHoursWorked": 450}]} }""" },
    };

    [Theory]
    [MemberData(nameof(Returns))]
    public void AReturn_IsTheOneTheSandboxTook(string form, string lines, decimal rate, string expected)
    {
        var (record, problems) = Write(form, lines, Detail(form, rate));

        Assert.Empty(problems);
        Assert.Equal(TaxBanditsStateReturnWriterTests.Plain(JsonNode.Parse(expected.Replace("STATE", form[3..5], StringComparison.Ordinal))), TaxBanditsStateReturnWriterTests.Plain(record["ReturnData"]));
    }

    [Theory]
    [InlineData("US-AK-TQ01C", "IsNoWageRptd", 1)]
    [InlineData("US-CA-DE9", "IsNoWageRptd", 3.4)]
    [InlineData("US-IL-UI340", "IsNoWageRptd", 1)]
    [InlineData("US-ME-UC1", "IsNoWageReported", 1)]
    [InlineData("US-PA-UC2", "IsNoWageReported", 2.7)]
    [InlineData("US-VT-C101", "IsNoWageReported", 1)]
    public void AQuarterWithoutWages_SaysSo_AndListsNobody(string form, string field, double rate)
    {
        var (record, problems) = Write(form, "1.1=0;7a=0.14;7c=0.17", new TaxBanditsStateDetail { UnemploymentRate = (decimal)rate, People = [new TaxBanditsStatePerson(null, "Bob Away")] });
        var lines = record["ReturnData"].AsObject().Single().Value.AsObject();

        Assert.Empty(problems);
        Assert.True((bool)lines[field]);
        Assert.Null(lines["EmpDetails"] ?? lines["EmployeeDetails"]);
    }

    [Theory]
    [InlineData("US-AK-TQ01C", "2=9000;4=7000", "occupation code")]
    [InlineData("US-CA-DE9", "A=9000;G=300", "wage plan code")]
    [InlineData("US-CA-DE9", "A=9000;G=200", "Line G")]
    [InlineData("US-FL-RT6", "2=9000;4=6000", "Line 4")]
    [InlineData("US-FL-RT6", "2=9000;4=7000", "US-FL-SUI")]
    [InlineData("US-IL-UI340", "2=9000;4=7000;5A=60", "Line 5A")]
    [InlineData("US-IL-UI340", "2=0", "US-IL-SUI")]
    [InlineData("US-ME-UC1", "3=9000;5=7000", "ReEmployME")]
    [InlineData("US-PA-UC2", "2=9000;4=7000", "credit week")]
    [InlineData("US-VT-C101", "10=9000;12=7000", "gender")]
    public void WhatIsMissing_IsSaidBefore(string form, string lines, string problem)
    {
        var employer = TaxBanditsStateReturnWriterTests.Employer();
        var detail = new TaxBanditsStateDetail { People = [new TaxBanditsStatePerson(TaxBanditsStateReturnWriterTests.Profile(form[3..5]), "Ann Smith") { InsuredWages = 9000, TaxableWages = 7000, Wage = new StateWagePerson { Wages = 9000, IncomeTaxWithheld = 300 } }] };

        Assert.Contains(TaxBanditsStateReturnWriterTests.Write(form, null, lines, detail: detail, employer: employer).Problems, said => said.Contains(problem, StringComparison.Ordinal));
    }

    [Fact]
    public void Florida_NeedsWages()
        => Assert.Contains(Write("US-FL-RT6", "2=0", new TaxBanditsStateDetail()).Problems, problem => problem.Contains("without wages", StringComparison.Ordinal));

    [Fact]
    public void Florida_ListsApart_WhoHadWagesInAnotherState()
    {
        var detail = new TaxBanditsStateDetail
        {
            UnemploymentRate = 2.7m,
            People = [new TaxBanditsStatePerson(TaxBanditsStateReturnWriterTests.Profile("FL"), "Ann Smith Jr") { InsuredWages = 9000, TaxableWages = 3000, Wage = new StateWagePerson { OtherWagesOfYear = 4500, OtherTaxableWagesOfYear = 4000 } }],
        };
        var (record, problems) = Write("US-FL-RT6", "1.1=1;2=9000;3=6000;4=3000;5=81;9a=81", detail);
        var form = record["ReturnData"]["FormRT6"];
        var person = Assert.Single(form["OutOfStateEmpDetails"].AsArray());

        Assert.Empty(problems);
        Assert.Empty(form["FLEmpDetails"].AsArray());
        Assert.Equal((true, 4500m, 4000m), ((bool)form["IsOutOfStateWages"], (decimal)form["TotOutOfStateGrossWages"], (decimal)form["TotOutOfStateTaxableWages"]));
        Assert.Equal(("Jr", 9000m, 3000m, 4500m, 4000m), ((string)person["Suffix"], (decimal)person["FLGrossWages"], (decimal)person["FLTaxableWages"], (decimal)person["OutOfStateGrossWages"], (decimal)person["OutOfStateTaxableWages"]));
    }

    [Fact]
    public void Vermont_HasNoRateOfSomeonePaidASalary()
    {
        var detail = Detail("US-VT-C101", 1);
        var (record, _) = Write("US-VT-C101", "10=9000;12=7000", new TaxBanditsStateDetail { UnemploymentRate = 1, People = [detail.People[0] with { HourlyRate = null }] });
        var person = Assert.Single(record["ReturnData"]["FormC101"]["EmployeeDetails"].AsArray()).AsObject();

        Assert.Equal("Salaried", (string)person["EmploymentType"]);
        Assert.False(person.ContainsKey("HourlyRate") || person.ContainsKey("NumberOfHoursWorked"));
    }

    [Theory]
    [InlineData(null, "TaxBandits asks for the number of Maine's payroll processor license")]
    [InlineData("ANS19", "Maine's license number has 7 characters")]
    public void Maine_NeedsALicenseOfTheRightLength(string license, string problem)
    {
        var (_, problems) = Write("US-ME-UC1", "3=9000;5=7000", Detail("US-ME-UC1", 1), license);

        Assert.StartsWith(problem, Assert.Single(problems), StringComparison.Ordinal);
    }

    private static TaxBanditsStateDetail Detail(string form, decimal rate)
    {
        var profile = TaxBanditsStateReturnWriterTests.Profile(form[3..5]);

        profile.OccupationCode = "43-3031";
        profile.WorkAreaCode = "31";
        profile.Gender = PayProfileGender.Female;

        return new TaxBanditsStateDetail
        {
            UnemploymentRate = rate,
            People =
            [
                new TaxBanditsStatePerson(profile, "Ann Smith")
                {
                    InsuredWages = 9000,
                    TaxableWages = 7000,
                    CreditWeeks = 13,
                    HourlyRate = 20,
                    Wage = new StateWagePerson { Wages = 9000, IncomeTaxWages = 9000, IncomeTaxWithheld = 300, WagePlanCode = "S", Hours = 450, Month1 = true, Month2 = true, Month3 = true },
                },
            ],
        };
    }

    private static (JsonNode Record, IList<string> Problems) Write(string form, string lines, TaxBanditsStateDetail detail, string license = "ANS1983")
    {
        var employer = TaxBanditsStateReturnWriterTests.Employer();

        employer.Put(new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT", MaineProcessorLicense = license });

        return TaxBanditsStateReturnWriterTests.Write(form, null, lines, detail: detail, employer: employer);
    }
}
