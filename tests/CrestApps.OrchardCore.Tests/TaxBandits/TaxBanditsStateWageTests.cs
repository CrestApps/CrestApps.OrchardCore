using System.Net;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Filing a state's unemployment return through TaxBandits from the pay runs: each employee's wages, hours and months, and
/// Vermont's approval of TaxBandits.
/// </summary>
public sealed class TaxBanditsStateWageTests
{
    private const string Vermont = "v2.0.0/statefilings/vtui/";
    private const string California = "v2.0.0/statefilings/cawhui/";
    private const string Pennsylvania = "v2.0.0/statefilings/paui/";
    private const string Transmit = "v2.0.0/statefilings/Transmit";
    private const string NotApproved = """{ "SubmissionId": null, "SuccessRecords": null, "ErrorRecords": [{ "SequenceId": "1", "RecordId": "rec-1", "Errors": [{ "Id": "S00-003935", "Name": "Transmit", "Message": "Invalid transmit request. TPA (Third-Party Authorization) must be obtained for the business associated with the return before it can be transmitted to the state." }] }], "Errors": null }""";

    [Fact]
    public async Task Vermont_IsAskedToApproveTaxBanditsFirst_AndThenGetsTheWages()
    {
        // Arrange
        var handler = Handler(Vermont)
            .Answer(Transmit, NotApproved, HttpStatusCode.BadRequest)
            .Answer(Transmit, Saved("TRANSMITTED"))
            .Answer(Vermont + "tparequest", """{ "SuccessRecords": [{ "StatusCd": "TPA001" }], "ErrorRecords": null, "Errors": null }""")
            .Answer(Vermont + "tpaapproval", """{ "SuccessRecords": [{ "StatusCd": "TPA002" }], "ErrorRecords": null, "Errors": null }""")
            .Answer(Vermont + "update", Saved("CREATED"));
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, profileId) = await PrepareAsync(harness, "US-VT", "US-VT-C101", "7656787");

        // Act
        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.True(first.Submission is not null, string.Join(" ", first.Errors));

        var second = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId, choice: TaxBanditsOptions.VermontApproved);

        // Assert
        var person = Assert.Single(handler.CallsTo(Vermont + "create").Single().Body["StateUIRecords"][0]["ReturnData"]["FormC101"]["EmployeeDetails"].AsArray());

        Assert.Equal((profileId, "123456781", 6000m, "Female"), ((string)person["EmployeeSequenceId"], (string)person["SSN"], (decimal)person["GrossWages"], (string)person["Gender"]));
        Assert.Equal(("Hourly", 30m, 200m), ((string)person["EmploymentType"], (decimal)person["HourlyRate"], (decimal)person["NumberOfHoursWorked"]));

        Assert.Equal(EFileSubmissionStatus.Failed, first.Submission.Status);
        Assert.Contains("approve the request", Assert.Single(first.Submission.Messages), StringComparison.Ordinal);

        var asked = handler.CallsTo(Vermont + "tparequest").Single().Body["Businesses"][0];

        Assert.Equal(("biz-1", "7656787"), ((string)asked["BusinessId"], (string)asked["UIIdNum"]));
        Assert.Equal("biz-1", (string)handler.CallsTo(Vermont + "tpaapproval").Single().Body["Businesses"][0]["BusinessId"]);
        Assert.Equal((EFileSubmissionStatus.Submitted, "sub-1/rec-1"), (second.Submission.Status, second.Submission.ExternalId));
        Assert.Single(handler.CallsTo(Vermont + "create"));
    }

    [Fact]
    public async Task California_GetsThePlanCodeOfItsWageFile()
    {
        var handler = Handler(California).Answer(Transmit, Saved("TRANSMITTED"));
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _) = await PrepareAsync(harness, "US-CA", "US-CA-DE9", "12352114", Tax("US-CA-SDI", 39), Tax("US-CA-SIT", 100, IncomeTaxCategories.IncomeTax));

        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        var form = handler.CallsTo(California + "create").Single().Body["StateWhUIRecords"][0]["ReturnData"]["FormDE9"];
        var person = Assert.Single(form["EmpDetails"].AsArray());

        Assert.Equal(("S", 6000m, 6000m, 200m), ((string)person["WageCode"], (decimal)person["TotalWages"], (decimal)person["PITWages"], (decimal)person["PITTaxWH"]));
        Assert.Equal((1, 1, 0), ((int)form["NumOfEmp"]["TotMonth1Emp"], (int)form["NumOfEmp"]["TotMonth2Emp"], (int)form["NumOfEmp"]["TotMonth3Emp"]));
    }

    [Fact]
    public async Task Pennsylvania_GetsTheWeeksItsRecipeCounts()
    {
        var handler = Handler(Pennsylvania).Answer(Transmit, Saved("TRANSMITTED"));
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _) = await PrepareAsync(harness, "US-PA", "US-PA-UC2", "53-74291", Tax("US-PA-SUI-EE", 2.1m));

        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        // Two pay periods of two weeks each, Sunday to Saturday.
        Assert.Equal(4, (int)Assert.Single(handler.CallsTo(Pennsylvania + "create").Single().Body["StateUIRecords"][0]["ReturnData"]["FormUC2"]["EmployeeDetails"].AsArray())["NumberOfCreditWeeks"]);
    }

    private static FakePlaidHandler Handler(string form)
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "TokenType": "Bearer", "ExpiresIn": 3600, "Errors": null }""")
            .Answer(form + "create", Saved("CREATED"));

    private static string Saved(string status)
        => $$"""{ "SubmissionId": "sub-1", "SuccessRecords": [{ "SequenceId": "1", "BusinessId": "biz-1", "RecordId": "rec-1", "Status": "{{status}}", "Errors": null }], "ErrorRecords": null, "Errors": null }""";

    private static PayStatementLine Tax(string code, decimal amount, string category = IncomeTaxCategories.Unemployment)
        => new() { Type = PayLineType.Tax, TaxCode = code, TaxCategory = category, Jurisdiction = code[..5], Payer = PayLinePayer.Employee, TaxableWages = 3000, SubjectWages = 3000, Amount = amount };

    // Two pays of 100 hours at 30 each, for the periods with October 12 and November 12.
    private static async Task<(string FilingId, string ProfileId)> PrepareAsync(CalendarTestHarness harness, string state, string form, string account, params PayStatementLine[] taxes)
    {
        await PayrollTaxFormRecipes.SeedAsync(harness, $"payroll-tax-forms-{state.ToLowerInvariant()}.recipe.json", form);

        var setup = await PayRunTests.SetUpAsync(harness);
        var member = await WorkforceTests.AddWorkerAsync(harness, "Ira Stone");

        return await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(setup.EmployerId);
            var complete = TaxBanditsReturnWriterTests.Employer();

            employer.TaxId = complete.TaxId;
            employer.SignatoryName = complete.SignatoryName;
            employer.ContactName = complete.ContactName;
            employer.ContactEmail = complete.ContactEmail;
            employer.ContactPhone = complete.ContactPhone;
            employer.Address = complete.Address;
            employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = state, AccountId = account }];
            employer.TaxValues = [new EmployerTaxValue { TaxCode = $"{state}-SUI", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 1 }] }];
            employer.Put(new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT" });
            await employers.UpdateAsync(employer);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.NewAsync();

            profile.StaffMemberId = member.ItemId;
            profile.EmployerId = setup.EmployerId;
            profile.Gender = PayProfileGender.Female;
            await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "123-45-6781");
            await profiles.CreateAsync(profile);

            var store = services.GetRequiredService<PayStatementStore>();
            var regular = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG")).ItemId;

            foreach (var (number, start) in new[] { (1, new DateOnly(2026, 10, 4)), (2, new DateOnly(2026, 11, 1)) })
            {
                await store.CreateAsync(new PayStatement
                {
                    ItemId = $"wagestatement0000000000000{number}",
                    RunId = setup.RunId,
                    Number = $"W{number}",
                    EmployerId = setup.EmployerId,
                    StaffMemberId = member.ItemId,
                    ProfileId = profile.ItemId,
                    PeriodStart = start,
                    PeriodEnd = start.AddDays(13),
                    PayDate = start.AddDays(19),
                    Status = PayStatementStatus.Paid,
                    Currency = "USD",
                    Gross = 3000,
                    Snapshot = new PayStatementSnapshot { EmployeeName = "Ira Stone" },
                    Lines =
                    [
                        new PayStatementLine { Type = PayLineType.Earning, PayCodeId = regular, Hours = 100, Rate = 30, Amount = 3000 },
                        Tax($"{state}-SUI", 30),
                        .. taxes,
                    ],
                });
            }

            var prepared = await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, form, 2026, 4, CalendarTestHarness.User("filer", CrestApps.OrchardCore.Payroll.PayrollPermissions.ManagePayrollFilings.Name));

            Assert.True(prepared.Succeeded, string.Join(" ", prepared.Errors));

            return (prepared.Filing.ItemId, profile.ItemId);
        });
    }
}
