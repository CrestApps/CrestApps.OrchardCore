using System.Text;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Filing Forms W-2 through TaxBandits: the boxes, the codes of box 12 and each state's amounts, with the social security
/// number added on the way.
/// </summary>
public sealed class TaxBanditsWageFilingTests
{
    private const string Create = "v1.7.3/FormW2/Create";
    private const string Transmit = "v1.7.3/FormW2/Transmit";
    private const string Status = "v1.7.3/FormW2/Status";

    [Fact]
    public async Task TheForms_HaveTheirBoxesCodesAndStates_AndTheFilingIsFiledOnceAccepted()
    {
        // Arrange
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person) = await PrepareAsync(harness, Person());

        handler
            .Answer(Create, Answer(person, "CREATED"))
            .Answer(Status, Answer(person, "ACCEPTED"));

        // Act
        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

        // Assert
        Assert.DoesNotContain("123456781", Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content)), StringComparison.Ordinal);

        var body = handler.CallsTo(Create).Single().Body;
        var business = body["ReturnHeader"]["Business"];
        var form = body["ReturnData"][0];
        var amounts = form["W2FormData"];

        Assert.Equal(("NONEAPPLY", "REGULAR941"), ((string)business["KindOfEmployer"], (string)business["KindOfPayer"]));
        Assert.False(body["SubmissionManifest"].AsObject().ContainsKey("IRSFilingType"));
        Assert.Equal(("123456781", "Ira", "Stone"), ((string)form["Employee"]["SSN"], (string)form["Employee"]["FirstNm"], (string)form["Employee"]["LastNm"]));
        Assert.Equal((50000m, 5000m, 3100m), ((decimal)amounts["B1Wages"], (decimal)amounts["B2FedTaxWH"], (decimal)amounts["B4SocSecTaxWH"]));
        Assert.True((bool)amounts["B13IsRetPlan"]);

        // Five codes: four in fields of their own, and the fifth in the list.
        Assert.Equal(["C", "D", "W", "DD"], new[] { "a", "b", "c", "d" }.Select(letter => (string)amounts[$"B12{letter}Cd"]));
        Assert.Equal(("TP", 400m), ((string)Assert.Single(amounts["AddnlCdDetails"].AsArray())["B12eCd"], (decimal)amounts["AddnlCdDetails"][0]["B12eAmt"]));
        Assert.Equal("102", (string)amounts["B14bTTOC1"]);

        var states = amounts["States"].AsArray();

        Assert.Equal([("PA", "12345678", 30000m, 921m), ("OH", "52123456", 20000m, 500m)], states.Select(state => ((string)state["B15StateCd"], (string)state["B15StateIdNum"], (decimal)state["B16StateWages"], (decimal)state["B17StateTax"])));
        Assert.Equal(("PITTSBURGH", 300m), ((string)Assert.Single(states[0]["LocalityData"].AsArray())["LocalityNm"], (decimal)states[0]["LocalityData"][0]["LocalTax"]));
        Assert.Equal((EFileSubmissionStatus.Accepted, PayrollFilingStatus.Filed), (accepted.Status, filing.Status));
    }

    [Fact]
    public async Task AFormTaxBanditsWouldRefuse_IsNotWritten_AndSaysWhy()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var person = Person();

        // A plan whose kind isn't known, and a state that gave the employer no account.
        person.Boxes["11"] = 100;
        person.JurisdictionAmounts[0].AccountId = null;

        var (filingId, _) = await PrepareAsync(harness, person, taxId: "912-70-6789");
        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Null(result.Submission);
        Assert.Collection(
            result.Errors,
            error => Assert.Contains("social security number", error, StringComparison.Ordinal),
            error => Assert.Contains("box 11", error, StringComparison.Ordinal),
            error => Assert.Contains("US-PA", error, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Errors, error => error.Contains("912-70-6789", StringComparison.Ordinal));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task SomeoneWithoutAPayProfile_IsNamed_AndNothingIsSent()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _) = await PrepareAsync(harness, Person());

        await WithoutProfilesAsync(harness, filingId);

        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Null(result.Submission);
        Assert.Contains(result.Errors, error => error.Contains("Ira Stone", StringComparison.Ordinal));
        Assert.Empty(handler.Calls);
    }

    internal static Task WithoutProfilesAsync(CalendarTestHarness harness, params string[] filingIds)
        => harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();

            foreach (var id in filingIds)
            {
                var filing = await filings.FindByIdAsync(id);

                filing.People[0].ProfileId = null;
                await filings.UpdateAsync(filing);
            }
        });

    internal static PayrollFilingPerson Person()
        => new()
        {
            Name = "Ira Stone",
            Boxes = new()
            {
                ["1"] = 50000,
                ["2"] = 5000,
                ["3"] = 50000,
                ["4"] = 3100,
                ["5"] = 50000,
                ["6"] = 725,
                ["12DD"] = 300,
                ["12D"] = 1000,
                ["12C"] = 50,
                ["12W"] = 200,
                ["12TP"] = 400,
                ["12E"] = 0,
            },
            Codes = new() { ["14b"] = "102" },
            JurisdictionAmounts =
            [
                new PayrollFilingJurisdictionAmount { Jurisdiction = "US-PA", AccountId = "12345678", Wages = 30000, Tax = 921 },
                new PayrollFilingJurisdictionAmount { Jurisdiction = "US-PA-PITTSBURGH", Name = "PITTSBURGH", Wages = 30000, Tax = 300 },
                new PayrollFilingJurisdictionAmount { Jurisdiction = "US-OH", AccountId = "52123456", Wages = 20000, Tax = 500 },
            ],
        };

    private static FakePlaidHandler Handler()
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "Errors": null }""")
            .Answer(Transmit, """{ "StatusCode": 200, "SubmissionId": "sub-1", "FormW2Records": { "SuccessRecords": [{ "RecordId": "rec-p", "Status": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""");

    private static string Answer(string profileId, string status)
        => TaxBanditsContractorFilingTests.Answer((profileId, "rec-p", status, null)).Replace("Form1099Records", "FormW2Records", StringComparison.Ordinal);

    internal static async Task<(string FilingId, string PersonId)> PrepareAsync(CalendarTestHarness harness, PayrollFilingPerson person, string taxId = "123-45-6781")
    {
        var employerId = (await PayRunTests.SetUpAsync(harness)).EmployerId;
        var memberId = (await CrestApps.OrchardCore.Tests.Workforce.WorkforceTests.AddWorkerAsync(harness, person.Name)).ItemId;

        return await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(employerId);
            var complete = TaxBanditsReturnWriterTests.Employer();

            employer.TaxId = complete.TaxId;
            employer.ContactName = complete.ContactName;
            employer.ContactEmail = complete.ContactEmail;
            employer.ContactPhone = complete.ContactPhone;
            employer.Address = complete.Address;
            await employers.UpdateAsync(employer);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.NewAsync();

            profile.StaffMemberId = memberId;
            profile.EmployerId = employerId;
            profile.HomeAddress = new Address { Country = "US", Region = "NV", AddressLine1 = "2 Oak St", City = "Reno", PostalCode = "89501" };
            await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, taxId);
            await profiles.CreateAsync(profile);

            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filing = await filings.NewAsync();

            person.ProfileId = profile.ItemId;
            filing.EmployerId = employerId;
            filing.Form = UnitedStatesTaxForms.FormW2;
            filing.Year = 2026;
            filing.People = [person];
            await filings.CreateAsync(filing);

            return (filing.ItemId, profile.ItemId);
        });
    }
}
