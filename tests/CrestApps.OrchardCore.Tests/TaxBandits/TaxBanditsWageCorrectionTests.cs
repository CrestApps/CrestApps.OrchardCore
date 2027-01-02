using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Forms W-2c, the corrections of filed Forms W-2, as the TaxBandits sandbox took them and refused them.
/// </summary>
public sealed class TaxBanditsWageCorrectionTests
{
    private const string Create = "v1.7.3/FormW2C/Create";
    private const string Update = "v1.7.3/FormW2C/Update";
    private const string Transmit = "v1.7.3/FormW2C/Transmit";
    private const string Status = "v1.7.3/FormW2C/Status";

    [Fact]
    public async Task ACorrection_SendsWhatWasFiledAndWhatIsRight_AndItsAnswerFilesIt()
    {
        // Arrange: less pay, another last name, a new code D, no code W, and a changed tax in Ohio.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (originalId, amendedId, person) = await AmendAsync(harness, now =>
        {
            now.Name = "Ira Stones";
            now.Boxes["1"] = 49000;
            now.Boxes["12E"] = 700;
            now.Boxes.Remove("12W");
            now.JurisdictionAmounts[2].Tax = 450;
        });

        handler
            .Answer(Create, Answer(person, "CREATED"))
            .Answer(Status, Answer(person, "ACCEPTED"));

        // Act
        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var (original, filing) = await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();

            return (await filings.FindByIdAsync(originalId), await filings.FindByIdAsync(amendedId));
        }, commit: false);

        // Assert
        Assert.DoesNotContain("123456781", Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content)), StringComparison.Ordinal);

        var body = handler.CallsTo(Create).Single().Body;
        var form = body["ReturnData"][0];
        var (before, now) = (form["PrevReportedW2FormData"], form["CorrectedW2FormData"]);

        Assert.Equal((true, false), ((bool)body["SubmissionManifest"]["IsFederalFiling"], (bool)body["SubmissionManifest"]["IsStateFiling"]));
        Assert.True((bool)form["Manifest"]["IsEmployeeSSNNameCorrection"]);
        Assert.Equal(("123456781", "Stone"), ((string)form["PrevReportedEmployeeData"]["SSN"], (string)form["PrevReportedEmployeeData"]["LastNm"]));
        Assert.Equal(("123456781", "Stones"), ((string)form["CorrectedEmployeeData"]["SSN"], (string)form["CorrectedEmployeeData"]["LastNm"]));
        Assert.Equal((50000m, 49000m), ((decimal)before["B1Wages"], (decimal)now["B1Wages"]));

        // A tax needs its wages beside it, also when they stay.
        Assert.Equal((5000m, 5000m), ((decimal)before["B2FedTaxWH"], (decimal)now["B2FedTaxWH"]));

        // Only the codes that change, each with the same letter on both sides.
        Assert.Equal((null, 0m, "E", 700m), ((string)before["B12aCd"], (decimal)before["B12aAmt"], (string)now["B12aCd"], (decimal)now["B12aAmt"]));
        Assert.Equal(("W", 200m, null, 0m), ((string)before["B12bCd"], (decimal)before["B12bAmt"], (string)now["B12bCd"], (decimal)now["B12bAmt"]));
        Assert.Null(now["B12cCd"]);

        // The states get theirs apart.
        Assert.Null(now["States"]);
        Assert.Equal((EFileSubmissionStatus.Accepted, PayrollFilingStatus.Amended, PayrollFilingStatus.Filed), (accepted.Status, original.Status, filing.Status));
    }

    [Theory]
    [InlineData(450, 20000, "CORRECTION")]
    [InlineData(0, 0, "VOID")]
    public async Task AState_GetsItsCorrectionApart(int tax, int wages, string kind)
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (_, amendedId, person) = await AmendAsync(harness, now => (now.JurisdictionAmounts[2].Tax, now.JurisdictionAmounts[2].Wages) = (tax, wages));

        handler
            .Answer(Create, Answer(person, "CREATED", "OH"))
            .Answer(Status, Answer(person, "ACCEPTED", "OH"));

        // The Social Security Administration has nothing to correct.
        Assert.Contains("Only state amounts differ", Assert.Single((await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId)).Errors), StringComparison.Ordinal);

        var submitted = await SubmitStateAsync(harness, amendedId, "OH");
        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var body = handler.CallsTo(Create).Single().Body;
        var form = body["ReturnData"][0];
        var (before, state) = (form["PrevReportedW2FormData"]["States"][0], Assert.Single(form["CorrectedW2FormData"]["States"].AsArray()));

        Assert.Equal((false, true), ((bool)body["SubmissionManifest"]["IsFederalFiling"], (bool)body["SubmissionManifest"]["IsStateFiling"]));
        Assert.Equal((500m, (decimal)tax), ((decimal)before["B17StateTax"], (decimal)state["B17StateTax"]));
        Assert.Equal((kind, "52123456"), ((string)state["StateCorrectionType"], (string)state["B15StateIdNum"]));
        Assert.Equal(EFileSubmissionStatus.Accepted, accepted.Status);

        // Pennsylvania has no change.
        Assert.Null(await harness.RunAsync(services => services.GetRequiredService<IEFilingService>().FindTargetAsync(TaxBanditsStateCopies.TargetTypeOf("PA"), amendedId), commit: false));
    }

    [Fact]
    public async Task SomeoneReportedByMistake_GoesToZero_AndTheAnswerIsReadForThem()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (_, amendedId, person) = await AmendAsync(harness, now => now.Name = null);

        handler
            .Answer(Create, Answer(person, "CREATED"))
            .Answer(Status, Answer(person, "ACCEPTED"));

        // Two codes too many for the form, so only these stay.
        await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var amended = await filings.FindByIdAsync(amendedId);
            var original = await filings.FindByIdAsync(amended.AmendsId);

            amended.People = [];
            original.People[0].Codes = [];
            original.People[0].Boxes = new() { ["1"] = 50000, ["2"] = 5000, ["12D"] = 1000 };
            await filings.UpdateAsync(amended);
            await filings.UpdateAsync(original);

            return true;
        });

        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var form = handler.CallsTo(Create).Single().Body["ReturnData"][0];

        Assert.Equal((50000m, 0m), ((decimal)form["PrevReportedW2FormData"]["B1Wages"], (decimal)form["CorrectedW2FormData"]["B1Wages"]));
        Assert.Equal((true, false), ((bool)form["PrevReportedW2FormData"]["B13IsRetPlan"], (bool)form["CorrectedW2FormData"]["B13IsRetPlan"]));
        Assert.Equal(EFileSubmissionStatus.Accepted, (await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId)).Status);
    }

    [Fact]
    public async Task ARejectedCorrection_TakesThePlaceOfTheOneTaxBanditsHolds()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (_, amendedId, person) = await AmendAsync(harness, now => now.Boxes["1"] = 49000);

        handler
            .Answer(Create, Answer(person, "CREATED"))
            .Answer(Status, Answer(person, "REJECTED"))
            .Answer(Status, Answer(person, "REJECTED"))
            .Answer(Update, Answer(person, "CREATED"));

        var first = await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId);

        Assert.Equal(EFileSubmissionStatus.Rejected, (await TaxBanditsEFileTransportTests.CheckAsync(harness, first.Submission.ItemId)).Status);
        Assert.True((await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId)).Succeeded);

        // TaxBandits saves a second one when the number isn't here.
        Assert.Equal("rec-p", (string)handler.CallsTo(Update).Single().Body["ReturnData"][0]["Manifest"]["RecordId"]);
    }

    [Fact]
    public async Task WhatTaxBanditsCantCorrect_IsSaid_AndNothingIsSent()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (_, amendedId, _) = await AmendAsync(harness, now =>
        {
            now.TaxIdHint = "0000";
            now.Boxes["11"] = 100;
            now.Codes["14b"] = "103";
        });

        var errors = (await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId)).Errors;

        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, error => error.Contains("The social security number of Ira Stone changed", StringComparison.Ordinal));
        Assert.Equal(2, errors.Count(error => error.Contains("can't be corrected through TaxBandits", StringComparison.Ordinal)));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task SomeoneWithoutAPayProfile_IsNamed_AndNothingIsSent()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (originalId, amendedId, _) = await AmendAsync(harness, now => now.Boxes["1"] = 51000);

        await TaxBanditsWageFilingTests.WithoutProfilesAsync(harness, originalId, amendedId);

        var result = await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId);

        Assert.Null(result.Submission);
        Assert.Contains(result.Errors, error => error.Contains("Ira Stone", StringComparison.Ordinal));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public void TheStatesThatGetCorrections_GetCopiesToo()
        => Assert.Empty(TaxBanditsForms.CorrectionStates.Except(TaxBanditsForms.CopyStates));

    private static FakePlaidHandler Handler()
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "Errors": null }""")
            .Answer(Transmit, """{ "StatusCode": 200, "SubmissionId": "sub-1", "FormW2CRecords": { "SuccessRecords": [{ "RecordId": "rec-p", "Status": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""");

    // The answers write the list with a small c, and the one to the sending with a capital.
    private static string Answer(string profileId, string status, string state = null)
    {
        var part = new JsonObject { ["Status"] = status, ["Errors"] = null };

        if (state is not null)
        {
            part["StateCd"] = state;
        }

        return new JsonObject
        {
            ["StatusCode"] = 200,
            ["SubmissionId"] = "sub-1",
            ["FormW2cRecords"] = new JsonObject
            {
                ["SuccessRecords"] = new JsonArray(new JsonObject { ["SequenceId"] = profileId, ["RecordId"] = "rec-p", [state is null ? "FederalReturn" : "StateReturns"] = state is null ? part : new JsonArray(part) }),
                ["ErrorRecords"] = null,
            },
            ["Errors"] = null,
        }.ToJsonString();
    }

    // A filed year, and its amendment with the change.
    private static async Task<(string OriginalId, string AmendedId, string PersonId)> AmendAsync(CalendarTestHarness harness, Action<PayrollFilingPerson> change)
    {
        var (originalId, personId) = await TaxBanditsWageFilingTests.PrepareAsync(harness, TaxBanditsWageFilingTests.Person());

        return await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var original = await filings.FindByIdAsync(originalId);
            var amended = await filings.NewAsync();
            var person = TaxBanditsWageFilingTests.Person();

            original.Status = PayrollFilingStatus.Filed;
            original.People[0].TaxIdHint = person.TaxIdHint = "6781";
            person.ProfileId = personId;
            change(person);
            (amended.EmployerId, amended.Form, amended.Year, amended.AmendsId, amended.People) = (original.EmployerId, original.Form, original.Year, originalId, [person]);
            await filings.UpdateAsync(original);
            await filings.CreateAsync(amended);

            return (originalId, amended.ItemId, personId);
        });
    }

    internal static Task<EFilingResult> SubmitStateAsync(CalendarTestHarness harness, string filingId, string state)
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
}
