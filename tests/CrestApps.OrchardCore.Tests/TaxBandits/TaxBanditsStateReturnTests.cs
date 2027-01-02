using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Filing a state's withholding return through TaxBandits from the pay runs: the newer version of the API, no PIN, and tax
/// ids only in the call.
/// </summary>
public sealed class TaxBanditsStateReturnTests
{
    private const string Create = "v2.0.0/statefilings/me941wh/create";
    private const string Update = "v2.0.0/statefilings/me941wh/update";
    private const string Transmit = "v2.0.0/statefilings/Transmit";
    private const string Status = "v2.0.0/statefilings/Status";

    [Fact]
    public async Task Maine_GetsEachEmployeeAndPayment_AndItsAnswerFilesTheForm()
    {
        // Arrange
        var handler = Handler()
            .Answer(Status, Asked("TRANSMITTED"))
            .Answer(Status, Asked("ACCEPTED"));
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, profileId) = await PrepareAsync(harness);

        // Act
        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId, isTest: false);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var waiting = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

        // Assert
        var record = handler.CallsTo(Create).Single().Body["StateWHRecords"][0];
        var form = record["ReturnData"]["Form941ME"];
        var person = Assert.Single(form["EmpDetails"].AsArray());

        Assert.Equal(("SEMIWEEKLY", 300m, 200m, 100m), ((string)form["DepositSchTyp"], (decimal)form["TotTaxWH"], (decimal)form["TotTaxPaid"], (decimal)form["TotWHDue"]));
        Assert.Equal((profileId, "123456781", 300m), ((string)person["EmployeeSequenceId"], (string)person["SSN"], (decimal)person["TaxWH"]));
        Assert.Null(record["ReturnHeader"]["SignatureDetails"]);

        // The payment made on November 25 is for the wages of November 20.
        var payment = Assert.Single(form["SemiWeeklyDepositor"]["Month2PaymentDetails"].AsArray());

        Assert.Equal(("11/20/2026", 200m, 200m), ((string)payment["PaymentDt"], (decimal)payment["PaymentAmt"], (decimal)form["SemiWeeklyDepositor"]["TotMonth2TaxLiab"]));
        Assert.DoesNotContain("123456781", Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content)), StringComparison.Ordinal);
        Assert.Contains("The state's tax agency", Assert.Single(submitted.Submission.Messages), StringComparison.Ordinal);
        Assert.Equal((EFileSubmissionStatus.Submitted, EFileSubmissionStatus.Accepted, PayrollFilingStatus.Filed), (waiting.Status, accepted.Status, filing.Status));
    }

    [Fact]
    public async Task ARejectedReturn_SaysWhy_AndIsSentAgainInItsPlace()
    {
        var handler = Handler()
            .Answer(Status, """{ "StateFilingRecords": [{ "SuccessRecords": null, "ErrorRecords": [{ "RecordId": "rec-1", "Status": "REJECTED", "Errors": [{ "Id": "R1", "Name": "Rejected State", "Message": "Unknown account" }] }] }], "Errors": null }""")
            .Answer(Update, Saved("CREATED"));
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _) = await PrepareAsync(harness);

        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);
        var rejected = await TaxBanditsEFileTransportTests.CheckAsync(harness, first.Submission.ItemId);
        var second = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        // The ten days to send it again are the federal agency's.
        Assert.Equal(EFileSubmissionStatus.Rejected, rejected.Status);
        Assert.Contains("R1: Unknown account", rejected.Messages);
        Assert.DoesNotContain(rejected.Messages, message => message.Contains("10 days", StringComparison.Ordinal));
        Assert.Equal((EFileSubmissionStatus.Submitted, "sub-1/rec-1"), (second.Submission.Status, second.Submission.ExternalId));

        var update = handler.CallsTo(Update).Single();

        Assert.Equal((HttpMethod.Put, "sub-1", "rec-1"), (update.Request.Method, (string)update.Body["SubmissionId"], (string)update.Body["StateWHRecords"][0]["RecordId"]));
        Assert.Single(handler.CallsTo(Create));
    }

    [Fact]
    public async Task ARefusedReturn_SaysWhy_AndReachesNoOne()
    {
        var handler = Handler(create: """{ "SubmissionId": null, "SuccessRecords": null, "ErrorRecords": [{ "SequenceId": "1", "RecordId": null, "Errors": [{ "Id": "S00", "Name": "WHIdNum", "Message": "Invalid account" }] }], "Errors": null }""", status: HttpStatusCode.BadRequest);
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);

        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, (await PrepareAsync(harness)).FilingId);

        Assert.Equal(EFileSubmissionStatus.Failed, result.Submission.Status);
        Assert.Equal("WHIdNum: Invalid account", Assert.Single(result.Submission.Messages));
        Assert.Empty(handler.CallsTo(Transmit));
    }

    private static FakePlaidHandler Handler(string create = null, HttpStatusCode status = HttpStatusCode.OK)
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "TokenType": "Bearer", "ExpiresIn": 3600, "Errors": null }""")
            .Answer(Create, create ?? Saved("CREATED"), status)
            .Answer(Transmit, Saved("TRANSMITTED"));

    private static string Saved(string status)
        => $$"""{ "SubmissionId": "sub-1", "SuccessRecords": [{ "SequenceId": "1", "RecordId": "rec-1", "FormType": "ME941WH", "Status": "{{status}}", "Errors": null }], "ErrorRecords": null, "Errors": null }""";

    private static string Asked(string status)
        => $$"""{ "StatusCode": "200", "StateFilingRecords": [{ "SuccessRecords": [{ "State": "ME", "SubmissionId": "sub-1", "RecordId": "rec-1", "Status": "{{status}}", "Errors": null }], "ErrorRecords": null }], "Errors": null }""";

    private static async Task<(string FilingId, string ProfileId)> PrepareAsync(CalendarTestHarness harness)
    {
        await PayrollTaxFormRecipes.SeedAsync(harness, "payroll-tax-forms-us-me.recipe.json", "US-ME-941ME");

        var setup = await PayRunTests.SetUpAsync(harness);
        var member = await WorkforceTests.AddWorkerAsync(harness, "Ira Stone", worker => worker.EmploymentType = EmploymentType.PartTime);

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
            employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "US-ME", AccountId = "1034-5978", DepositFrequency = DepositSchedules.SemiWeekly }];
            employer.Put(new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT" });
            await employers.UpdateAsync(employer);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.NewAsync();

            profile.StaffMemberId = member.ItemId;
            profile.EmployerId = setup.EmployerId;
            profile.HomeAddress = new Address { Country = "US", Region = "ME", AddressLine1 = "2 Oak St", City = "Augusta", PostalCode = "04330" };
            await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "123-45-6781");
            await profiles.CreateAsync(profile);

            var store = services.GetRequiredService<PayStatementStore>();

            foreach (var (number, payDate, tax) in new[] { (1, new DateOnly(2026, 11, 20), 200m), (2, new DateOnly(2026, 12, 18), 100m) })
            {
                await store.CreateAsync(new PayStatement
                {
                    ItemId = $"mainestatement000000000000{number}",
                    RunId = setup.RunId,
                    Number = $"M{number}",
                    EmployerId = setup.EmployerId,
                    StaffMemberId = member.ItemId,
                    ProfileId = profile.ItemId,
                    PeriodStart = payDate.AddDays(-19),
                    PeriodEnd = payDate.AddDays(-6),
                    PayDate = payDate,
                    Status = PayStatementStatus.Paid,
                    Currency = "USD",
                    Gross = 3000,
                    Snapshot = new PayStatementSnapshot { EmployeeName = "Ira Stone" },
                    Lines = [new PayStatementLine { Type = PayLineType.Tax, TaxCode = "US-ME-SIT", TaxCategory = IncomeTaxCategories.IncomeTax, Jurisdiction = "US-ME", Payer = PayLinePayer.Employee, TaxableWages = 3000, Amount = tax }],
                });
            }

            var deposits = services.GetRequiredService<ITaxDepositManager>();
            var deposit = await deposits.NewAsync();

            deposit.EmployerId = setup.EmployerId;
            deposit.Jurisdiction = "US-ME";
            deposit.PeriodStart = new DateOnly(2026, 11, 18);
            deposit.PeriodEnd = new DateOnly(2026, 11, 20);
            deposit.Amount = 200;
            deposit.PaidOn = new DateOnly(2026, 11, 25);
            await deposits.CreateAsync(deposit);

            var prepared = await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, "US-ME-941ME", 2026, 4, CalendarTestHarness.User("filer", CrestApps.OrchardCore.Payroll.PayrollPermissions.ManagePayrollFilings.Name));

            Assert.True(prepared.Succeeded, string.Join(" ", prepared.Errors));

            return (prepared.Filing.ItemId, profile.ItemId);
        });
    }
}
