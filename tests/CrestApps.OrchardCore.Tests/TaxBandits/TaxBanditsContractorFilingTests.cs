using System.Net;
using System.Text;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Filing Forms 1099-NEC through TaxBandits, where the agency answers for each contractor: no full tax id is kept with the
/// submission, nothing goes out until every form is saved, and a form the agency has isn't sent again.
/// </summary>
public sealed class TaxBanditsContractorFilingTests
{
    private const string Create = "v1.7.3/Form1099NEC/Create";
    private const string Update = "v1.7.3/Form1099NEC/Update";
    private const string Transmit = "v1.7.3/Form1099NEC/Transmit";
    private const string Status = "v1.7.3/Form1099NEC/Status";
    private const string PersonTaxId = "123-45-6781";
    private const string BusinessTaxId = "97-1234567";

    [Fact]
    public async Task TheForms_AreSentWithTheirTaxIds_WhichAreNotKept_AndTheFilingIsFiledOnceAllAreAccepted()
    {
        // Arrange
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person, business) = await PrepareAsync(harness);

        handler
            .Answer(Create, Answer((person, "rec-p", "CREATED", null), (business, "rec-b", "CREATED", null)))
            .Answer(Status, Answer((person, "rec-p", "ACCEPTED", null), (business, "rec-b", "SENT TO AGENCY", null)))
            .Answer(Status, Answer((person, "rec-p", "ACCEPTED", null), (business, "rec-b", "ACCEPTEDWITHERRORS", "Name and TIN don't match")));

        // Act
        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);
        var waiting = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

        // Assert
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal((EFileSubmissionStatus.Submitted, "sub-1"), (submitted.Submission.Status, submitted.Submission.ExternalId));

        var kept = Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content));

        Assert.DoesNotContain("123456781", kept, StringComparison.Ordinal);
        Assert.DoesNotContain(PersonTaxId, kept, StringComparison.Ordinal);
        Assert.DoesNotContain("971234567", kept, StringComparison.Ordinal);

        var body = handler.CallsTo(Create).Single().Body;
        var forms = body["ReturnData"].AsArray();

        Assert.Equal(("2026", true, false), ((string)body["SubmissionManifest"]["TaxYear"], (bool)body["SubmissionManifest"]["IsFederalFiling"], (bool)body["SubmissionManifest"]["IsStateFiling"]));
        Assert.Equal(("SSN", "123456781", "Ira", "Stone", 5000m, 100m, "102", "101"), (
            (string)forms[0]["Recipient"]["TINType"],
            (string)forms[0]["Recipient"]["TIN"],
            (string)forms[0]["Recipient"]["FirstNm"],
            (string)forms[0]["Recipient"]["LastNm"],
            (decimal)forms[0]["NECFormData"]["B1NEC"],
            (decimal)forms[0]["NECFormData"]["B1bCashTips"],
            (string)forms[0]["NECFormData"]["B1cTTOC1"],
            (string)forms[0]["NECFormData"]["B1cTTOC2"]));
        Assert.Equal(("EIN", "971234567", "Oak Studio LLC", 2160m), ((string)forms[1]["Recipient"]["TINType"], (string)forms[1]["Recipient"]["TIN"], (string)forms[1]["Recipient"]["FirstPayeeNm"], (decimal)forms[1]["NECFormData"]["B4FedTaxWH"]));

        // TaxBandits refuses an empty amount, so one that isn't there is left out.
        Assert.False(forms[1]["NECFormData"].AsObject().ContainsKey("B1bCashTips"));
        Assert.Equal(["rec-p", "rec-b"], handler.CallsTo(Transmit).Single().Body["RecordIds"].AsArray().Select(id => (string)id));
        Assert.Equal(EFileSubmissionStatus.Submitted, waiting.Status);
        Assert.Equal((EFileSubmissionStatus.Accepted, "sub-1"), (accepted.Status, accepted.ConfirmationNumber));
        Assert.Contains(accepted.Messages, message => message.Contains("Oak Studio LLC: ", StringComparison.Ordinal) && message.Contains("don't match", StringComparison.Ordinal));
        Assert.Equal((PayrollFilingStatus.Filed, new DateOnly(2027, 1, 20)), (filing.Status, filing.FiledOn));
    }

    [Fact]
    public async Task OneFormTaxBanditsRefuses_KeepsTheOthersUnsent_AndTheNextAttemptCompletesThem()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person, business) = await PrepareAsync(harness);

        handler
            .Answer(Create, Answer((person, "rec-p", "CREATED", null), (business, null, null, "TIN must have 9 digits.")), HttpStatusCode.MultipleChoices)
            .Answer(Status, Answer((person, "rec-p", "CREATED", null)))
            .Answer(Update, Answer((person, "rec-p", "CREATED", null), (business, "rec-b", "CREATED", null)));

        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);
        var sentAtFirst = handler.CallsTo(Transmit).Count();
        var second = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Equal((EFileSubmissionStatus.Failed, "sub-1", 0), (first.Submission.Status, first.Submission.ExternalId, sentAtFirst));
        Assert.Contains("Oak Studio LLC: ", Assert.Single(first.Submission.Messages), StringComparison.Ordinal);
        Assert.Equal(EFileSubmissionStatus.Submitted, second.Submission.Status);
        Assert.Single(handler.CallsTo(Create));

        var update = handler.CallsTo(Update).Single();

        Assert.Equal((HttpMethod.Put, "sub-1", "rec-p", null), (update.Request.Method, (string)update.Body["SubmissionManifest"]["SubmissionId"], (string)update.Body["ReturnData"][0]["RecordId"], (string)update.Body["ReturnData"][1]["RecordId"]));
        Assert.Equal(["rec-p", "rec-b"], handler.CallsTo(Transmit).Single().Body["RecordIds"].AsArray().Select(id => (string)id));
    }

    [Fact]
    public async Task OneFormTheAgencyRejects_IsNamed_AndOnlyThatOneIsSentAgain()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person, business) = await PrepareAsync(harness);

        handler
            .Answer(Create, Answer((person, "rec-p", "CREATED", null), (business, "rec-b", "CREATED", null)))
            .Answer(Status, Answer((person, "rec-p", "REJECTED", "TIN ERROR"), (business, "rec-b", "ACCEPTED", null)))
            .Answer(Update, Answer((person, "rec-p", "CREATED", null)));

        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);
        var rejected = await TaxBanditsEFileTransportTests.CheckAsync(harness, first.Submission.ItemId);
        var second = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Equal(EFileSubmissionStatus.Rejected, rejected.Status);
        Assert.Contains(rejected.Messages, message => message.StartsWith("Ira Stone: ", StringComparison.Ordinal) && message.EndsWith("TIN ERROR", StringComparison.Ordinal));
        Assert.DoesNotContain(rejected.Messages, message => message.Contains("Oak Studio", StringComparison.Ordinal));
        Assert.Contains(rejected.Messages, message => message.StartsWith("1 of 2 forms", StringComparison.Ordinal));
        Assert.Equal(EFileSubmissionStatus.Submitted, second.Submission.Status);
        Assert.Contains(second.Submission.Messages, message => message.StartsWith("1 form is with the agency already", StringComparison.Ordinal));
        Assert.Equal("rec-p", (string)Assert.Single(handler.CallsTo(Update).Single().Body["ReturnData"].AsArray())["RecordId"]);
        Assert.Equal(["rec-p"], handler.CallsTo(Transmit).Last().Body["RecordIds"].AsArray().Select(id => (string)id));
    }

    [Fact]
    public async Task AFormTaxBanditsWouldRefuse_IsNotWritten_AndNamesThePerson()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _, _) = await PrepareAsync(harness, personTaxId: "123456781", hasAddress: false);

        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Null(result.Submission);
        Assert.Equal(2, result.Errors.Count);
        Assert.All(result.Errors, error => Assert.Contains("Ira Stone", error, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Errors, error => error.Contains("123456781", StringComparison.Ordinal));
        Assert.Empty(handler.Calls);
    }

    [Theory]
    [InlineData("12-3456789", "EIN")]
    [InlineData("123-45-6789", "SSN")]
    [InlineData("912-70-6789", "ITIN")]
    [InlineData("912-93-6789", "ATIN")]
    [InlineData(" ", "NA")]
    [InlineData("123456789", null)]
    [InlineData("12-34567AB", null)]
    public void TheKindOfATaxId_IsReadFromItsDashes(string taxId, string kind)
        => Assert.Equal(kind, TaxBanditsTaxIds.KindOf(taxId));

    private static FakePlaidHandler Handler()
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "Errors": null }""")
            .Answer(Transmit, """{ "StatusCode": 200, "SubmissionId": "sub-1", "Form1099Records": { "SuccessRecords": [{ "RecordId": "rec-p", "Status": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""");

    internal static string Answer(params (string ProfileId, string RecordId, string Status, string Error)[] records)
    {
        string List(bool failed)
            => string.Join(", ", records.Where(record => (record.RecordId is null) == failed).Select(record =>
            {
                var errors = record.Error is null ? "null" : $$"""[{ "Id": "F68", "Name": "Rejected Record", "Message": "{{record.Error}}" }]""";

                return failed
                    ? $$"""{ "SequenceId": "{{record.ProfileId}}", "RecordId": null, "Errors": {{errors}} }"""
                    : $$"""{ "SequenceId": "{{record.ProfileId}}", "RecordId": "{{record.RecordId}}", "FederalReturn": { "Status": "{{record.Status}}", "Errors": {{errors}} } }""";
            }));

        return $$"""{ "StatusCode": 200, "SubmissionId": "sub-1", "Form1099Records": { "SuccessRecords": [{{List(failed: false)}}], "ErrorRecords": [{{List(failed: true)}}] }, "Errors": null }""";
    }

    internal static async Task<(string FilingId, string PersonId, string BusinessId)> PrepareAsync(CalendarTestHarness harness, string personTaxId = PersonTaxId, bool hasAddress = true)
    {
        await PayrollTaxFormRecipes.SeedAsync(harness, PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form1099Nec);

        var employerId = (await PayRunTests.SetUpAsync(harness)).EmployerId;
        var members = new[]
        {
            (await CrestApps.OrchardCore.Tests.Workforce.WorkforceTests.AddWorkerAsync(harness, "Ira Stone")).ItemId,
            (await CrestApps.OrchardCore.Tests.Workforce.WorkforceTests.AddWorkerAsync(harness, "Oak Studio LLC")).ItemId,
        };

        return await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(employerId);
            var complete = TaxBanditsReturnWriterTests.Employer();

            // Nobody signs these forms, so the employer has no PIN.
            employer.TaxId = complete.TaxId;
            employer.ContactPhone = complete.ContactPhone;
            employer.Address = complete.Address;
            await employers.UpdateAsync(employer);

            var person = await AddAsync(members[0], personTaxId, hasAddress);
            var business = await AddAsync(members[1], BusinessTaxId, true);
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filing = await filings.NewAsync();

            filing.EmployerId = employerId;
            filing.Form = UnitedStatesTaxForms.Form1099Nec;
            filing.Year = 2026;
            filing.People =
            [
                new PayrollFilingPerson { ProfileId = person, Name = "Ira Stone", Boxes = new() { ["1"] = 5000, ["1b"] = 100 }, Codes = new() { ["1c"] = "102, 101" } },
                new PayrollFilingPerson { ProfileId = business, Name = "Oak Studio LLC", Boxes = new() { ["1"] = 9000, ["4"] = 2160 } },
            ];
            await filings.CreateAsync(filing);

            return (filing.ItemId, person, business);

            async Task<string> AddAsync(string memberId, string taxId, bool withAddress)
            {
                var profiles = services.GetRequiredService<IPayProfileManager>();
                var profile = await profiles.NewAsync();

                profile.StaffMemberId = memberId;
                profile.EmployerId = employerId;
                profile.WorkerType = PayWorkerType.Contractor;
                profile.HomeAddress = withAddress ? new Address { Country = "US", Region = "NV", AddressLine1 = "2 Oak St", City = "Reno", PostalCode = "89501" } : null;
                await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, taxId);
                await profiles.CreateAsync(profile);

                return profile.ItemId;
            }
        });
    }
}
