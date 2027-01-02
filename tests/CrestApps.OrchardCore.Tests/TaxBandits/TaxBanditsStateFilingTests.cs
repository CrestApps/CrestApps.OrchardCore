using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Filing a state's yearly reconciliation through TaxBandits together with the state's copies of the year's Forms W-2. The
/// shapes are the ones its sandbox took.
/// </summary>
public sealed class TaxBanditsStateFilingTests
{
    private const string Create = "v1.7.3/FormW2/Create";
    private const string Transmit = "v1.7.3/FormW2/Transmit";
    private const string Status = "v1.7.3/FormW2/Status";

    [Fact]
    public async Task TheState_GetsItsOwnPeopleAndTheReconciliation_AndItsAnswerFilesTheForm()
    {
        // Arrange: Ira worked in West Virginia and Ohio, and Ann in Ohio only.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, people) = await PrepareAsync(harness, WestVirginia());

        handler
            .Answer(Create, Answer((people[0], "rec-1", "CREATED", null)))
            .Answer(Status, Answer((people[0], "rec-1", "TRANSMITTED", null)))
            .Answer(Status, Answer((people[0], "rec-1", "ACCEPTED", null)));

        // Act
        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var waiting = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

        // Assert
        var body = handler.CallsTo(Create).Single().Body;
        var record = Assert.Single(body["ReturnData"].AsArray());

        Assert.Equal((false, true), ((bool)body["SubmissionManifest"]["IsFederalFiling"], (bool)body["SubmissionManifest"]["IsStateFiling"]));
        Assert.Equal("123456781", (string)record["Employee"]["SSN"]);
        Assert.Equal("WV", (string)Assert.Single(record["W2FormData"]["States"].AsArray())["B15StateCd"]);

        var form = body["StateReconData"]["WV"]["FormIT103"];

        Assert.Equal(("12345678", 1, 900m, 225m, 900m), ((string)form["WVWithHoldingID"], (int)form["NumOf1099W2"], (decimal)form["TotalTaxWH1099W2"], (decimal)form["WHTaxDue"]["WVTaxQ2"], (decimal)form["WHTaxDue"]["TotalForYear"]));
        Assert.DoesNotContain("123456781", Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content)), StringComparison.Ordinal);
        Assert.Equal((EFileSubmissionStatus.Submitted, EFileSubmissionStatus.Accepted, PayrollFilingStatus.Filed), (waiting.Status, accepted.Status, filing.Status));
    }

    [Fact]
    public async Task ARejectedCopy_GoesInANewSubmission_AndAnAcceptedOneIsNeverSentTwice()
    {
        // Arrange: both worked in the state. TaxBandits doesn't send a corrected copy of the same submission again.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var filing = WestVirginia();
        var (filingId, people) = await PrepareAsync(harness, filing, bothInState: true);
        var rejected = Answer((people[0], "rec-1", "ACCEPTED", null), (people[1], "rec-2", "REJECTED", "STATE ACC NUMBER"));

        handler
            .Answer(Create, Answer((people[0], "rec-1", "CREATED", null), (people[1], "rec-2", "CREATED", null)))
            .Answer(Status, rejected)
            .Answer(Status, rejected)
            .Answer(Create, Answer("sub-2", (people[1], "rec-3", "CREATED", null)))
            .Answer(Status, Answer("sub-2", (people[1], "rec-3", "REJECTED", "STATE ACC NUMBER")))
            .Answer(Status, Answer("sub-2", (people[1], "rec-3", "REJECTED", "STATE ACC NUMBER")))
            .Answer(Status, rejected)
            .Answer(Create, Answer("sub-3", (people[1], "rec-4", "CREATED", null)));

        // Act
        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);
        var answer = await TaxBanditsEFileTransportTests.CheckAsync(harness, first.Submission.ItemId);
        var second = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        await TaxBanditsEFileTransportTests.CheckAsync(harness, second.Submission.ItemId);

        var third = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        // Assert
        Assert.Equal(EFileSubmissionStatus.Rejected, answer.Status);
        Assert.Contains(answer.Messages, message => message.StartsWith("Ann Lee: ", StringComparison.Ordinal) && message.EndsWith("STATE ACC NUMBER", StringComparison.Ordinal));
        Assert.Equal(("sub-2", "sub-3"), (second.Submission.ExternalId, third.Submission.ExternalId));
        Assert.Equal([2, 1, 1], handler.CallsTo(Create).Select(call => call.Body["ReturnData"].AsArray().Count));
        Assert.All(handler.CallsTo(Create).Skip(1), call => Assert.Equal(people[1], (string)call.Body["ReturnData"][0]["SequenceId"]));
        Assert.Empty(handler.CallsTo("v1.7.3/FormW2/Update"));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.BadRequest, """{ "StatusCode": 400, "Errors": null }""")]
    [InlineData(HttpStatusCode.OK, "<html></html>")]
    public async Task FormsSentBefore_AreNotSentAgain_WhenTaxBanditsDoesNotSayWhatBecameOfThem(HttpStatusCode status, string body)
    {
        // Arrange: the agency has Ira's form already.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, people) = await PrepareAsync(harness, WestVirginia(), bothInState: true);

        handler
            .Answer(Create, Answer((people[0], "rec-1", "CREATED", null), (people[1], "rec-2", "CREATED", null)))
            .Answer(Status, Answer((people[0], "rec-1", "ACCEPTED", null), (people[1], "rec-2", "REJECTED", "STATE ACC NUMBER")))
            .Answer(Status, body, status);

        // Act
        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        await TaxBanditsEFileTransportTests.CheckAsync(harness, first.Submission.ItemId);

        var second = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        // Assert
        Assert.Equal((EFileSubmissionStatus.Failed, first.Submission.ExternalId), (second.Submission.Status, second.Submission.ExternalId));
        Assert.Contains(second.Submission.Messages, message => message.Contains("nothing was sent", StringComparison.Ordinal));
        Assert.Single(handler.CallsTo(Create));
        Assert.Single(handler.CallsTo(Transmit));
    }

    [Fact]
    public void Maryland_GetsTheExemptionsOfEachCertificate_AmongTheAmountsOfTheForm()
    {
        var profile = new EmployeePayProfile
        {
            ItemId = "ira",
            HomeAddress = new Address { Country = "US", Region = "MD", AddressLine1 = "2 Oak St", City = "Towson", PostalCode = "21204" },
            Elections =
            [
                new TaxElection { Jurisdiction = "US-MD", EffectiveFrom = new DateOnly(2026, 1, 1), Values = new() { ["Exemptions"] = "2" } },
                new TaxElection { Jurisdiction = "US-MD", EffectiveFrom = new DateOnly(2027, 1, 1), Values = new() { ["Exemptions"] = "5" } },
            ],
        };
        var wages = new PayrollFiling { Form = UnitedStatesTaxForms.FormW2, Year = 2026, People = [Person("ira", "Ira Stone", "US-MD")] };
        var problems = new List<string>();
        var body = new TaxBanditsStateCopyWriter(wages, "MD", [], TaxBanditsReturnWriterTests.Employer(), problems, Localizer())
            .Write(TaxBanditsReturnWriterTests.Employer(), new Dictionary<string, TaxBanditsRecipient>(StringComparer.Ordinal) { ["ira"] = new(profile, "123-45-6781") });

        // TaxBandits ignores them anywhere else in the record, without an error.
        Assert.Empty(problems);
        Assert.Equal(2, (int)body["ReturnData"][0]["W2FormData"]["EmployeeStateSpecificData"]["MD"]["W4ExemptionCount"]);
    }

    [Fact]
    public async Task AStateWithoutAYearlyForm_GetsItsCopiesApart_AndTheFilingStaysADraft()
    {
        // Arrange: Ann worked in Ohio only, and the state tells what it still expects.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (_, people) = await PrepareAsync(harness, WestVirginia());
        var wagesId = await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var employer = (await filings.FindByIdAsync((await filings.GetAllAsync()).First().ItemId)).EmployerId;

            return (await filings.FindCurrentAsync(employer, UnitedStatesTaxForms.FormW2, 2026, 0)).ItemId;
        });
        var accepted = Answer((people[0], "rec-1", "ACCEPTED", null), (people[1], "rec-2", "ACCEPTED", null))
            .Replace("\"WV\"", "\"OH\"", StringComparison.Ordinal)
            .Replace("\"Errors\": null }] }", "\"Errors\": null, \"Info\": \"File Form IT 941.\" }] }", StringComparison.Ordinal);

        handler
            .Answer(Create, Answer((people[0], "rec-1", "CREATED", null), (people[1], "rec-2", "CREATED", null)).Replace("\"WV\"", "\"OH\"", StringComparison.Ordinal))
            .Answer(Status, accepted);

        // Act
        var submitted = await SubmitCopiesAsync(harness, "OH", wagesId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var answer = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var again = await SubmitCopiesAsync(harness, "OH", wagesId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(wagesId).AsTask(), commit: false);

        // Assert
        var body = handler.CallsTo(Create).Single().Body;

        Assert.Equal((false, true), ((bool)body["SubmissionManifest"]["IsFederalFiling"], (bool)body["SubmissionManifest"]["IsStateFiling"]));
        Assert.Equal(2, body["ReturnData"].AsArray().Count);
        Assert.All(body["ReturnData"].AsArray(), record => Assert.Equal("OH", (string)Assert.Single(record["W2FormData"]["States"].AsArray())["B15StateCd"]));
        Assert.Null(body["StateReconData"]);
        Assert.Equal((EFileSubmissionStatus.Accepted, PayrollFilingStatus.Draft), (answer.Status, filing.Status));
        Assert.Equal("File Form IT 941.", answer.Messages[^1]);
        Assert.NotEmpty(again.Errors);

        // West Virginia's go with its form, and no one has an amount in Georgia.
        await harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();

            Assert.Null(await eFiling.FindTargetAsync(TaxBanditsStateCopies.TargetTypeOf("WV"), wagesId));
            Assert.Null(await eFiling.FindTargetAsync(TaxBanditsStateCopies.TargetTypeOf("GA"), wagesId));
        });
    }

    [Theory]
    [InlineData("MA", "EeContributionMAPFML", 100)]
    [InlineData("OR", "StateTransitTaxWH", 30)]
    [InlineData("NJ", "CombNJUnempInsWrkFrceDevProgHCSubWH", 70)]
    public void AStateWithMoreAmounts_GetsTheOnesOfItsTaxes(string state, string field, int expected)
    {
        var (data, problems) = WriteCopies(state, Taxes());

        Assert.Empty(problems);
        Assert.Equal(expected, (decimal)data[field]);

        // A filing prepared before every tax was kept can't say them.
        Assert.Contains("prepare the filing again", Assert.Single(WriteCopies(state, null).Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, false, 0)]
    [InlineData("PFL-123", true, 0)]
    [InlineData("", true, 1)]
    [InlineData("A number that is too long", true, 1)]
    public void NewJersey_GetsFamilyLeaveOnlyOfAPrivatePlan(string approval, bool hasPlan, int problemCount)
    {
        var (data, problems) = WriteCopies("NJ", Taxes(), hasPlan ? new EmployerPrivatePlan { Program = "US-NJ-FLI", Approval = approval, EffectiveFrom = new DateOnly(2025, 1, 1) } : null);

        Assert.Equal(hasPlan, data.ContainsKey("FmlLeaveInsuranceWH"));
        Assert.Equal(hasPlan ? 50 : 0, (decimal?)data["FmlLeaveInsuranceWH"] ?? 0);
        Assert.Equal(problemCount, problems.Count);
    }

    [Fact]
    public void Missouri_GetsItsTotals_AndOhioTheSchoolDistrict()
    {
        var (_, problems, missouri) = WriteBody("MO", new PayrollFilingJurisdictionAmount { Jurisdiction = "US-MO", AccountId = "12345678", Wages = 30000, Tax = 900 });
        var total = missouri["StateReconData"]["MO"]["FormMOW3"];

        Assert.Empty(problems);
        Assert.Equal(("12345678", 1, 900m, "Pat Doe"), ((string)total["MOWithHoldingID"], (int)total["NumOfW2"], (decimal)total["TotalMOTaxWHW2"], (string)total["ContactPersonNm"]));

        var (_, none, ohio) = WriteBody(
            "OH",
            new PayrollFilingJurisdictionAmount { Jurisdiction = "US-OH", AccountId = "12345678", Wages = 30000, Tax = 900 },
            new PayrollFilingJurisdictionAmount { Jurisdiction = "US-OH-SCHOOLDISTRICT", LocalCode = "2513", Name = "SCHOOLDISTRICT 2513", Wages = 30000, Tax = 300 });
        var district = Assert.Single(ohio["ReturnData"][0]["W2FormData"]["States"][0]["LocalityData"].AsArray());

        Assert.Empty(none);
        Assert.Equal(("E", "2513"), ((string)district["TaxTypeCd"], (string)district["SchoolDistrictNum"]));
    }

    [Fact]
    public void EveryState_GetsItsCopiesOneWayOnly()
        => Assert.DoesNotContain(TaxBanditsForms.CopyStates, state => TaxBanditsForms.FormOf(state) is not null);

    [Fact]
    public async Task WithoutTheYearsFormsW2_NothingIsSent()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _) = await PrepareAsync(harness, WestVirginia(), hasWages: false);
        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Contains("Forms W-2 first", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public void Alabama_HasEachMonthsPayment_AndWhatBecomesOfAnOverpayment()
    {
        var filing = Filing("US-AL-A3", ("Statements", 2), ("M1", 500), ("M12", 500), ("1", 1200), ("2", 1000), ("3", -200));
        var deposits = new[] { Deposit(1, 500), Deposit(12, 700) };
        var (form, problems) = Write(filing, deposits, TaxBanditsChoices.Refund);
        var months = form["FormA3"]["IncomeTaxWHAndRemitt"].AsArray();
        var payment = form["FormA3"]["PaymentDetails"];

        Assert.Empty(problems);
        Assert.Equal(("Dec", 500m, 700m), ((string)months[11]["Month"], (decimal)months[11]["TaxWH"], (decimal)months[11]["TaxRemitt"]));
        Assert.Equal((0m, 200m, "Refund"), ((decimal)payment["TotTaxDue"], (decimal)payment["TotOverpayment"], (string)payment["OverpaymentType"]));
        Assert.Equal(200, TaxBanditsForms.BalanceOf(filing).Overpaid);

        // A small one is always a credit, and the payments have to add up to line 1.
        filing.Boxes["3"] = -50;

        var (small, unrecorded) = Write(filing, deposits[..1], TaxBanditsChoices.Refund);

        Assert.Equal("Credit", (string)small["FormA3"]["PaymentDetails"]["OverpaymentType"]);
        Assert.Equal(0, TaxBanditsForms.BalanceOf(filing).Overpaid);
        Assert.Contains("record the missing deposits", Assert.Single(unrecorded), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DepositSchedules.Quarterly, 0, "Quarterly", 0)]
    [InlineData(DepositSchedules.TwiceMonthly, 0, "SemiMonthly", 0)]
    [InlineData(null, 0, null, 1)]
    [InlineData(DepositSchedules.Annual, 3, "Annual", 1)]
    public void Idaho_SaysHowOftenTheEmployerPays_AndTakesNoContractors(string schedule, int contractors, string cycle, int problemCount)
    {
        var (form, problems) = Write(Filing("US-ID-967", ("1", 30000), ("2", 900), ("3", 800), ("4", 100), ("7", 100), ("8", 1), ("9", contractors), ("10", 1), ("12a", 100)), schedule: schedule);

        Assert.Equal((cycle, 100m, 0m), ((string)form["Form967"]["FilingCycle"], (decimal)form["Form967"]["BalanceDue"], (decimal)form["Form967"]["Overpayment"]));
        Assert.Equal(problemCount, problems.Count);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(50, 0, 1)]
    [InlineData(0, 50, 1)]
    public void Maryland_IsTakenOnlyWhenTheYearIsPaid(int due, int overpaid, int problemCount)
    {
        var (form, problems) = Write(Filing("US-MD-MW508", ("1a", 1), ("2", 900), ("3a", 900), ("3c", 900), ("4", due), ("5", overpaid), ("Payroll", 30000)));

        Assert.Equal(("541511", 30000m, "Pat Doe"), ((string)form["FormMW508"]["NAICSCd"], (decimal)form["FormMW508"]["TotWagesW2"], (string)form["FormMW508"]["EmployerRep"]["Name"]));
        Assert.Equal(problemCount, problems.Count);
    }

    [Fact]
    public void Connecticut_HasItsQuarters()
    {
        var (form, problems) = Write(Filing("US-CT-CTW3", ("1", 1000), ("2", 30000), ("3", 2), ("Q1", 250), ("Q2", 250), ("Q3", 250), ("Q4", 250)));

        Assert.Empty(problems);
        Assert.Equal((2, 1000m, 1000m, false), ((int)form["FormCTW3"]["TotNumOfW2Forms"], (decimal)form["FormCTW3"]["TotTaxWH"], (decimal)form["FormCTW3"]["CTTaxWH"]["TotTaxWH"], (bool)form["FormCTW3"]["IsHouseHoldEr"]));
    }

    private static (JsonObject Form, List<string> Problems) Write(PayrollFiling filing, TaxDeposit[] deposits = null, string overpayment = null, string schedule = DepositSchedules.Quarterly)
    {
        var employer = TaxBanditsReturnWriterTests.Employer();
        var problems = new List<string>();

        employer.SignatoryName = "Pat Doe";
        employer.SignatoryTitle = "President";
        employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = filing.Form[..5], AccountId = "12345678", DepositFrequency = schedule }];
        employer.Put(new UnitedStatesEmployerSettings { IndustryCode = "541511" });

        return (new TaxBanditsReconciliationWriter(filing, employer, problems, Localizer()).Write(deposits ?? [], overpayment), problems);
    }

    private static List<PayrollFilingTaxAmount> Taxes()
        =>
        [
            new() { TaxCode = "US-MA-PFML-EE", Wages = 30000, Tax = 100 },
            new() { TaxCode = "US-OR-STT", Wages = 30000, Tax = 30 },
            new() { TaxCode = "US-NJ-SUI-EE", Wages = 30000, Tax = 60 },
            new() { TaxCode = "US-NJ-WF-EE", Wages = 30000, Tax = 10 },
            new() { TaxCode = "US-NJ-FLI", Wages = 30000, Tax = 50 },
        ];

    private static (JsonObject Data, List<string> Problems) WriteCopies(string state, List<PayrollFilingTaxAmount> taxes, EmployerPrivatePlan plan = null)
    {
        var (data, problems, _) = WriteBody(plan, state, new PayrollFilingJurisdictionAmount { Jurisdiction = "US-" + state, AccountId = "12345678", Wages = 30000, Tax = 900, Taxes = taxes });

        return (data, problems);
    }

    private static (JsonObject Data, List<string> Problems, JsonObject Body) WriteBody(string state, params PayrollFilingJurisdictionAmount[] amounts)
        => WriteBody(null, state, amounts);

    private static (JsonObject Data, List<string> Problems, JsonObject Body) WriteBody(EmployerPrivatePlan plan, string state, params PayrollFilingJurisdictionAmount[] amounts)
    {
        var employer = TaxBanditsReturnWriterTests.Employer();
        var person = Person("ira", "Ira Stone");
        var problems = new List<string>();

        employer.SignatoryName = "Pat Doe";
        employer.SignatoryTitle = "President";
        employer.PrivatePlans = plan is null ? [] : [plan];
        person.JurisdictionAmounts = [.. amounts];

        var profile = new EmployeePayProfile { HomeAddress = new Address { Country = "US", Region = state, AddressLine1 = "2 Oak St", City = "Town", PostalCode = "21204" } };
        var body = new TaxBanditsStateCopyWriter(new PayrollFiling { Form = UnitedStatesTaxForms.FormW2, Year = 2026, People = [person] }, state, null, employer, problems, Localizer())
            .Write(employer, new Dictionary<string, TaxBanditsRecipient>(StringComparer.Ordinal) { ["ira"] = new(profile, "123-45-6781") });

        return (body["ReturnData"][0]["W2FormData"]["EmployeeStateSpecificData"]?[state] as JsonObject, problems, body);
    }

    private static Task<EFilingResult> SubmitCopiesAsync(CalendarTestHarness harness, string state, string filingId)
        => harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();

            return await eFiling.SubmitAsync(new EFileSubmissionRequest
            {
                Target = await eFiling.FindTargetAsync(TaxBanditsStateCopies.TargetTypeOf(state), filingId),
                Format = TaxBanditsConstants.FormatName,
                Transport = TaxBanditsConstants.TransportName,
            }, null);
        });

    private static IStringLocalizer Localizer()
    {
        var localizer = new Mock<IStringLocalizer>();

        localizer.Setup(s => s[It.IsAny<string>()]).Returns((string text) => new LocalizedString(text, text));
        localizer.Setup(s => s[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string text, object[] values) => new LocalizedString(text, string.Format(System.Globalization.CultureInfo.InvariantCulture, text, values)));

        return localizer.Object;
    }

    private static PayrollFiling WestVirginia()
        => Filing("US-WV-IT103", ("Q1", 225), ("Q2", 225), ("Q3", 225), ("Q4", 225), ("A", 900), ("Statements", 1), ("B", 900));

    private static PayrollFiling Filing(string form, params (string Number, decimal Amount)[] boxes)
        => new() { Form = form, Year = 2026, Boxes = boxes.ToDictionary(box => box.Number, box => box.Amount, StringComparer.Ordinal) };

    private static TaxDeposit Deposit(int month, decimal amount)
        => new() { Jurisdiction = "US-AL", PeriodEnd = new DateOnly(2026, month, 28), Amount = amount };

    private static FakePlaidHandler Handler()
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "Errors": null }""")
            .Answer(Transmit, """{ "StatusCode": 200, "SubmissionId": "sub-1", "FormW2Records": { "SuccessRecords": [{ "RecordId": "rec-1", "Status": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""");

    private static string Answer(params (string ProfileId, string RecordId, string Status, string Error)[] records)
        => Answer("sub-1", records);

    private static string Answer(string submissionId, params (string ProfileId, string RecordId, string Status, string Error)[] records)
        => $$"""{ "StatusCode": 200, "SubmissionId": "{{submissionId}}", "FormW2Records": { "SuccessRecords": [{{string.Join(", ", records.Select(record => $$"""{ "SequenceId": "{{record.ProfileId}}", "RecordId": "{{record.RecordId}}", "FederalReturn": null, "StateReturns": [{ "StateCd": "WV", "Status": "{{record.Status}}", "Errors": {{(record.Error is null ? "null" : $$"""[{ "Id": "F04-ST-10001", "Name": "Rejected State", "Message": "{{record.Error}}" }]""")}} }] }"""))}}], "ErrorRecords": null }, "Errors": null }""";

    private static async Task<(string FilingId, string[] People)> PrepareAsync(CalendarTestHarness harness, PayrollFiling form, bool bothInState = false, bool hasWages = true)
    {
        await PayrollTaxFormRecipes.SeedAsync(harness, "payroll-tax-forms-us-wv.recipe.json", form.Form);

        var employerId = (await PayRunTests.SetUpAsync(harness)).EmployerId;
        var members = new[]
        {
            (await CrestApps.OrchardCore.Tests.Workforce.WorkforceTests.AddWorkerAsync(harness, "Ira Stone")).ItemId,
            (await CrestApps.OrchardCore.Tests.Workforce.WorkforceTests.AddWorkerAsync(harness, "Ann Lee")).ItemId,
        };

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
            employer.Registrations = [.. employer.Registrations, new EmployerTaxRegistration { Jurisdiction = "US-WV", AccountId = "12345678" }];
            await employers.UpdateAsync(employer);

            var people = new[]
            {
                await AddAsync(members[0], "123-45-6781"),
                await AddAsync(members[1], "123-45-6782"),
            };

            if (hasWages)
            {
                await CreateAsync(new PayrollFiling
                {
                    Form = UnitedStatesTaxForms.FormW2,
                    Year = 2026,
                    People = [Person(people[0], "Ira Stone", "US-WV", "US-OH"), Person(people[1], "Ann Lee", bothInState ? "US-WV" : "US-OH")],
                });
            }

            return (await CreateAsync(form), people);

            async Task<string> AddAsync(string memberId, string taxId)
            {
                var profiles = services.GetRequiredService<IPayProfileManager>();
                var profile = await profiles.NewAsync();

                profile.StaffMemberId = memberId;
                profile.EmployerId = employerId;
                profile.HomeAddress = new Address { Country = "US", Region = "WV", AddressLine1 = "2 Oak St", City = "Charleston", PostalCode = "25301" };
                await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, taxId);
                await profiles.CreateAsync(profile);

                return profile.ItemId;
            }

            async Task<string> CreateAsync(PayrollFiling source)
            {
                var filings = services.GetRequiredService<IPayrollFilingManager>();
                var filing = await filings.NewAsync();

                filing.EmployerId = employerId;
                filing.Form = source.Form;
                filing.Year = source.Year;
                filing.Boxes = source.Boxes;
                filing.People = source.People;
                await filings.CreateAsync(filing);

                return filing.ItemId;
            }
        });
    }

    private static PayrollFilingPerson Person(string profileId, string name, params string[] states)
        => new()
        {
            ProfileId = profileId,
            Name = name,
            Boxes = new() { ["1"] = 50000, ["2"] = 5000 },
            JurisdictionAmounts = [.. states.Select(state => new PayrollFilingJurisdictionAmount { Jurisdiction = state, AccountId = "12345678", Wages = 30000, Tax = 900 })],
        };
}
