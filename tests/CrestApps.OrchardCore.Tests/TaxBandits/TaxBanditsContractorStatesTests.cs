using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// The states' copies of Forms 1099-NEC, and the corrections of filed ones, as the TaxBandits sandbox took them and refused
/// them.
/// </summary>
public sealed class TaxBanditsContractorStatesTests
{
    private const string Original = "v1.7.3/Form1099NEC/";
    private const string Correction = "v1.7.3/Form1099NecCorrection/";

    [Fact]
    public async Task AState_GetsItsCopiesApart_AndItsAnswerDoesNotFileTheForms()
    {
        // Arrange: one contractor in North Carolina, the other in Alabama, whose Forms W-2 go with a yearly form.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person, business) = await TaxBanditsContractorFilingTests.PrepareAsync(harness);

        await ChangeAsync(harness, filingId, filing =>
        {
            filing.People[0].JurisdictionAmounts = [Paid("US-NC", 5000)];
            filing.People[1].JurisdictionAmounts = [Paid("US-AL", 6000), Paid("US-TX", 3000)];
        });

        handler
            .Answer(Original + "Create", Answer(person, "CREATED", "NC"))
            .Answer(Original + "Status", Answer(person, "ACCEPTED", "NC"));

        // Act
        var states = await StatesAsync(harness, filingId);
        var submitted = await TaxBanditsWageCorrectionTests.SubmitStateAsync(harness, filingId, "NC");

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);

        // Assert: Texas takes none.
        Assert.Equal([("AL", true, false), ("NC", true, false), ("TX", false, false)], states);

        var body = handler.CallsTo(Original + "Create").Single().Body;
        var form = Assert.Single(body["ReturnData"].AsArray());

        Assert.Equal((false, true), ((bool)body["SubmissionManifest"]["IsFederalFiling"], (bool)body["SubmissionManifest"]["IsStateFiling"]));
        Assert.Equal(("123456781", 5000m), ((string)form["Recipient"]["TIN"], (decimal)form["NECFormData"]["B1NEC"]));
        Assert.Equal(("NC", 0m, null, 5000m), Of(Assert.Single(form["NECFormData"]["States"].AsArray())));
        Assert.DoesNotContain("123456781", Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content)), StringComparison.Ordinal);
        Assert.Equal((EFileSubmissionStatus.Accepted, PayrollFilingStatus.Draft), (accepted.Status, (await FindAsync(harness, filingId)).Status));
        Assert.NotEqual(person, business);
    }

    [Fact]
    public async Task ACorrection_NamesTheFiledForm_AndSendsWhatIsRight()
    {
        // Arrange: one contractor was paid more under another name, the other should have had no form.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person, business) = await TaxBanditsContractorFilingTests.PrepareAsync(harness);

        await FileAsync(harness, handler, filingId, person, business);

        var amendedId = await AmendAsync(harness, filingId, amended =>
        {
            amended.People[0].Name = "Ira Stones";
            amended.People[0].Boxes["1"] = 5100;
            amended.People.RemoveAt(1);
        });

        handler
            .Answer(Correction + "Create", Answers((person, "cor-p", "CREATED"), (business, "cor-b", "CREATED")))
            .Answer(Correction + "Status", Answers((person, "cor-p", "ACCEPTED"), (business, "cor-b", "ACCEPTED")));

        // Act
        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);

        // Assert
        var forms = handler.CallsTo(Correction + "Create").Single().Body["ReturnData"].AsArray();

        Assert.Equal(("rec-p", "RECIPIENT_AMOUNT"), ((string)forms[0]["Manifest"]["PrevReportedRecordId"], (string)forms[0]["Manifest"]["CorrectionType"]));
        Assert.Equal(("123456781", "Stones", 5100m), ((string)forms[0]["CorrectedRecipientData"]["TIN"], (string)forms[0]["CorrectedRecipientData"]["LastNm"], (decimal)forms[0]["NECFormData"]["B1NEC"]));
        Assert.Equal(("rec-b", "VOID", null, 0m), ((string)forms[1]["Manifest"]["PrevReportedRecordId"], (string)forms[1]["Manifest"]["CorrectionType"], forms[1]["CorrectedRecipientData"], (decimal)forms[1]["NECFormData"]["B1NEC"]));
        Assert.Equal((EFileSubmissionStatus.Accepted, PayrollFilingStatus.Filed), (accepted.Status, (await FindAsync(harness, amendedId)).Status));
        Assert.Equal(PayrollFilingStatus.Amended, (await FindAsync(harness, filingId)).Status);
    }

    [Fact]
    public async Task AContractorWhoseStateWasWrong_IsTakenOffOneState_AndGetsAnOriginalCopyInTheOther()
    {
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, person, _) = await TaxBanditsContractorFilingTests.PrepareAsync(harness);

        await ChangeAsync(harness, filingId, filing => filing.People[0].JurisdictionAmounts = [Paid("US-NC", 5000)]);
        handler
            .Answer(Original + "Create", Answer(person, "CREATED", "NC"))
            .Answer(Original + "Status", Answer(person, "ACCEPTED", "NC"))
            .Answer(Original + "Status", Answer(person, "ACCEPTED", "NC"))
            .Answer(Correction + "Create", Answer(person, "CREATED", "NC"))
            .Answer(Original + "Create", Answer(person, "CREATED", "SC"));

        var first = await TaxBanditsWageCorrectionTests.SubmitStateAsync(harness, filingId, "NC");

        await TaxBanditsEFileTransportTests.CheckAsync(harness, first.Submission.ItemId);

        var amendedId = await AmendAsync(harness, filingId, amended => amended.People[0].JurisdictionAmounts = [Paid("US-SC", 5000)]);

        // The Internal Revenue Service has nothing to correct.
        Assert.Contains("Only state amounts differ", Assert.Single((await TaxBanditsEFileTransportTests.SubmitAsync(harness, amendedId)).Errors), StringComparison.Ordinal);
        Assert.Equal([("NC", true, false), ("SC", true, false)], await StatesAsync(harness, amendedId));

        var north = await TaxBanditsWageCorrectionTests.SubmitStateAsync(harness, amendedId, "NC");
        var south = await TaxBanditsWageCorrectionTests.SubmitStateAsync(harness, amendedId, "SC");

        Assert.True(north.Succeeded, string.Join(" ", north.Errors));
        Assert.True(south.Succeeded, string.Join(" ", south.Errors));

        var correction = handler.CallsTo(Correction + "Create").Single().Body["ReturnData"][0];
        var state = Assert.Single(correction["NECFormData"]["States"].AsArray());

        Assert.Equal(("rec-p", "AMOUNT", "VOID"), ((string)correction["Manifest"]["PrevReportedRecordId"], (string)correction["Manifest"]["CorrectionType"], (string)state["TypeOfCorrection"]));
        Assert.Equal(("NC", 0m, null, 0m), Of(state));
        Assert.Equal(("SC", 0m, null, 5000m), Of(handler.CallsTo(Original + "Create").Last().Body["ReturnData"][0]["NECFormData"]["States"][0]));
    }

    [Fact]
    public async Task WhatCantBeCorrected_IsSaid_AndNothingIsSent()
    {
        // Arrange: the forms were filed on the agency's own site, and someone was left out.
        var handler = Handler();
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var (filingId, _, _) = await TaxBanditsContractorFilingTests.PrepareAsync(harness);
        PayrollFilingPerson left = null;

        await ChangeAsync(harness, filingId, filing =>
        {
            left = filing.People[1];
            filing.People.RemoveAt(1);
        });

        var mixedId = await AmendAsync(harness, filingId, amended =>
        {
            amended.People[0].Boxes["1"] = 5100;
            amended.People.Add(left);
        });
        var errors = (await TaxBanditsEFileTransportTests.SubmitAsync(harness, mixedId)).Errors;

        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, error => error.StartsWith("Oak Studio LLC was not on the filed forms", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("filed another way", StringComparison.Ordinal));
        Assert.Empty(handler.Calls);

        // With only the one left out there is nothing to correct, so the original form goes.
        handler.Answer(Original + "Create", Answers((left.ProfileId, "rec-b", "CREATED")));
        await ChangeAsync(harness, mixedId, amended => amended.People[0].Boxes["1"] = 5000);

        Assert.True((await TaxBanditsEFileTransportTests.SubmitAsync(harness, mixedId)).Succeeded);
        Assert.Equal(left.ProfileId, (string)Assert.Single(handler.CallsTo(Original + "Create").Single().Body["ReturnData"].AsArray())["SequenceId"]);
    }

    private static (string State, decimal Tax, string Account, decimal Income) Of(JsonNode state)
        => ((string)state["StateCd"], (decimal)state["StateWH"], (string)state["StateIdNum"], (decimal)state["StateIncome"]);

    private static PayrollFilingJurisdictionAmount Paid(string state, decimal amount)
        => new() { Jurisdiction = state, Wages = amount };

    private static FakePlaidHandler Handler()
        => new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "Errors": null }""")
            .Answer(Original + "Transmit", """{ "StatusCode": 200, "SubmissionId": "sub-1", "Form1099Records": { "SuccessRecords": [{ "RecordId": "rec-p", "Status": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""")
            .Answer(Correction + "Transmit", """{ "StatusCode": 200, "SubmissionId": "sub-1", "Form1099Records": { "SuccessRecords": [{ "RecordId": "cor-p", "Status": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""");

    private static string Answers(params (string ProfileId, string RecordId, string Status)[] records)
        => TaxBanditsContractorFilingTests.Answer([.. records.Select(record => (record.ProfileId, record.RecordId, record.Status, (string)null))]);

    private static string Answer(string profileId, string status, string state)
        => $$"""{ "StatusCode": 200, "SubmissionId": "sub-1", "Form1099Records": { "SuccessRecords": [{ "SequenceId": "{{profileId}}", "RecordId": "rec-p", "FederalReturn": null, "StateReturns": [{ "StateCd": "{{state}}", "Status": "{{status}}", "Errors": null }] }], "ErrorRecords": null }, "Errors": null }""";

    private static async Task FileAsync(CalendarTestHarness harness, FakePlaidHandler handler, string filingId, string person, string business)
    {
        var accepted = Answers((person, "rec-p", "ACCEPTED"), (business, "rec-b", "ACCEPTED"));

        handler
            .Answer(Original + "Create", Answers((person, "rec-p", "CREATED"), (business, "rec-b", "CREATED")))
            .Answer(Original + "Status", accepted)
            .Answer(Original + "Status", accepted);

        var submitted = await TaxBanditsEFileTransportTests.SubmitAsync(harness, filingId);

        Assert.Equal(EFileSubmissionStatus.Accepted, (await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId)).Status);
    }

    private static Task<PayrollFiling> FindAsync(CalendarTestHarness harness, string filingId)
        => harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

    private static Task<List<(string State, bool HasPage, bool GoesWithForm)>> StatesAsync(CalendarTestHarness harness, string filingId)
        => harness.RunAsync(async services =>
        {
            var filing = await services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId);

            return (await services.GetRequiredService<TaxBanditsStateCopiesReader>().ReadAsync(filing)).Select(row => (row.State, row.HasPage, row.GoesWithForm)).ToList();
        }, commit: false);

    private static Task<bool> ChangeAsync(CalendarTestHarness harness, string filingId, Action<PayrollFiling> change)
        => harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filing = await filings.FindByIdAsync(filingId);

            change(filing);
            await filings.UpdateAsync(filing);

            return true;
        });

    private static Task<string> AmendAsync(CalendarTestHarness harness, string filingId, Action<PayrollFiling> change)
        => harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var original = await filings.FindByIdAsync(filingId);
            var amended = await filings.NewAsync();

            original.Status = PayrollFilingStatus.Filed;
            (amended.EmployerId, amended.Form, amended.Year, amended.AmendsId) = (original.EmployerId, UnitedStatesTaxForms.Form1099Nec, original.Year, filingId);
            amended.People =
            [
                .. original.People.Select(person => new PayrollFilingPerson
                {
                    ProfileId = person.ProfileId,
                    Name = person.Name,
                    TaxIdHint = person.TaxIdHint,
                    TaxIdHash = person.TaxIdHash,
                    Boxes = new(person.Boxes, StringComparer.Ordinal),
                    Codes = new(person.Codes ?? [], StringComparer.Ordinal),
                    JurisdictionAmounts = [.. person.JurisdictionAmounts],
                }),
            ];
            change(amended);
            await filings.UpdateAsync(original);
            await filings.CreateAsync(amended);

            return amended.ItemId;
        });
}
