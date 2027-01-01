using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Form 941-X, the correction of a filed Form 941, as the TaxBandits sandbox took it and refused it.
/// </summary>
public sealed class TaxBanditsCorrectionTests
{
    private static readonly Dictionary<string, decimal> _filed = new(StringComparer.Ordinal) { ["2"] = 10000, ["3"] = 1000, ["5a"] = 10000, ["5c"] = 10000, ["7"] = 0 };

    [Fact]
    public void TaxReportedTooLow_IsDue_WithOnlyTheLinesThatChange()
    {
        var (form, problems, data) = Write(new() { ["2"] = 11000, ["5a"] = 11000, ["5c"] = 11000 }, []);

        Assert.Empty(problems);
        Assert.Equal(("ADJUSTED", 153m, 153m), ((string)form["TypeOfError"], (decimal)form["CombinedTaxAmt"], (decimal)form["TotalAmt"]));
        Assert.Equal((11000m, 10000m, 1000m, 124m), ((decimal)form["TotalCorrectionAmt"]["SocialSecurityTaxCashWagesAmt"], (decimal)form["OriginallyReportedOrPrevCorrection"]["SocialSecurityTaxCashWagesAmt"], (decimal)form["CorrectionReportedDifference"]["SocialSecurityTaxCashWagesAmt"], (decimal)form["TaxCorrection"]["SocialSecurityTaxCashWagesAmt"]));
        Assert.Null(form["TotalCorrectionAmt"]["FedIncomeTaxWHAmt"]);
        Assert.Null(form["TaxCorrection"]["WagesAmt"]);
        Assert.Equal("EFTPS", (string)data["IRSPaymentType"]);
    }

    [Theory]
    [InlineData(TaxBanditsChoices.Adjust, TaxBanditsChoices.Repaid, "Is4aRpdOrReimb")]
    [InlineData(TaxBanditsChoices.Adjust, TaxBanditsChoices.NotWithheld, "Is4cAdjNotWth")]
    [InlineData(TaxBanditsChoices.Claim, TaxBanditsChoices.Repaid, "Is5aRpdReimb")]
    [InlineData(TaxBanditsChoices.Claim, TaxBanditsChoices.Consent, "Is5bWrttnCnsnt")]
    [InlineData(TaxBanditsChoices.Claim, TaxBanditsChoices.NotWithheld, "Is5dClmNotWth")]
    [InlineData(TaxBanditsChoices.Adjust, TaxBanditsChoices.Consent, null)]
    [InlineData(TaxBanditsChoices.Claim, null, null)]
    public void TaxReportedTooHigh_SaysWhatHappenedWithTheEmployeesShare(string kind, string share, string certification)
    {
        var (form, problems, data) = Write(new() { ["3"] = 900 }, new() { [TaxBanditsOptions.OverpaidTax] = kind, [TaxBanditsOptions.EmployeeShare] = share });
        var marked = form["Certifications"].AsObject().Where(pair => pair.Key != "Is3FiledW2W2c" && (bool)pair.Value).Select(pair => pair.Key);

        Assert.Equal((kind, -100m), ((string)form["TypeOfError"], (decimal)form["TotalAmt"]));
        Assert.Equal(certification is null ? [] : [certification], marked);
        Assert.Equal(certification is null ? 1 : 0, problems.Count);
        Assert.Null(data["IRSPaymentType"]);
    }

    [Theory]
    [InlineData(1900, TaxBanditsChoices.Adjust, 1)]
    [InlineData(1100, TaxBanditsChoices.Adjust, 0)]
    [InlineData(1100, TaxBanditsChoices.Claim, 1)]
    public void AFormThatRaisesOneTaxAndLowersAnother_IsSentOnlyAsACredit(int incomeTax, string kind, int problemCount)
        => Assert.Equal(problemCount, Write(new() { ["3"] = incomeTax, ["5a"] = 9000, ["5c"] = 9000 }, new() { [TaxBanditsOptions.OverpaidTax] = kind, [TaxBanditsOptions.EmployeeShare] = TaxBanditsChoices.Repaid }).Problems.Count);

    [Theory]
    [InlineData(TaxBanditsOptions.Explanation, null)]
    [InlineData(TaxBanditsOptions.WageStatementsFiled, null)]
    [InlineData(TaxBanditsOptions.FoundOn, null)]
    [InlineData(TaxBanditsOptions.FoundOn, "2026-02-15")]
    public void WhatTheFormAsks_IsNeeded(string option, string value)
        => Assert.Single(Write(new() { ["3"] = 1100 }, new() { [option] = value }).Problems);

    [Fact]
    public void WithoutAChange_OrWithAnAmountBelowZero_NothingIsSent()
    {
        Assert.Contains("Nothing differs", Assert.Single(Write([], []).Problems), StringComparison.Ordinal);
        Assert.Contains(Write(new() { ["3"] = 1100, ["7"] = -0.02m }, []).Problems, problem => problem.Contains("below zero", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnAmendedQuarter_GoesOnForm941X_AndItsAnswerFilesIt()
    {
        // Arrange: a filed quarter, and its amendment with more wages.
        var handler = new FakePlaidHandler()
            .Answer("v2/tbsauth", """{ "StatusCode": 200, "AccessToken": "token-1", "Errors": null }""")
            .Answer("v1.7.3/Form941X/Create", """{ "StatusCode": 200, "SubmissionId": "sub-1", "Form941XRecords": { "SuccessRecords": [{ "SequenceId": "1", "RecordId": "rec-1", "RecordStatus": "Created" }], "ErrorRecords": null }, "Errors": null }""")
            .Answer("v1.7.3/Form941X/Transmit", """{ "StatusCode": 200, "SubmissionId": "sub-1", "Form941XRecords": { "SuccessRecords": [{ "RecordId": "rec-1", "RecordStatus": "Transmitted" }], "ErrorRecords": null }, "Errors": null }""")
            .Answer("v1.7.3/Form941X/Status", """{ "StatusCode": 200, "SubmissionId": "sub-1", "Form941XRecords": { "SuccessRecords": [{ "RecordId": "rec-1", "RecordStatus": "Accepted" }], "ErrorRecords": null }, "Errors": null }""");
        await using var harness = await TaxBanditsEFileTransportTests.CreateHarnessAsync(handler);
        var originalId = await TaxBanditsEFileTransportTests.PrepareAsync(harness);
        var amendedId = await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IPayrollFilingService>();
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filed = await service.MarkFiledAsync(await filings.FindByIdAsync(originalId), new DateOnly(2027, 1, 15), "first", null, oldValuesConfirmed: true);
            var amended = await service.AmendAsync(filed.Filing, null);

            Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
            amended.Filing.Boxes["3"] = amended.Filing.Boxes.GetValueOrDefault("3") + 100;
            await filings.UpdateAsync(amended.Filing);

            return amended.Filing.ItemId;
        });

        // Act
        var submitted = await harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();

            var request = new EFileSubmissionRequest
            {
                Target = await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, amendedId),
                Format = TaxBanditsConstants.FormatName,
                Transport = TaxBanditsConstants.TransportName,
            };

            foreach (var (name, value) in Choices([], "2027-01-18"))
            {
                request.Options[name] = value;
            }

            return await eFiling.SubmitAsync(request, null);
        });

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var accepted = await TaxBanditsEFileTransportTests.CheckAsync(harness, submitted.Submission.ItemId);
        var (original, filing) = await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();

            return (await filings.FindByIdAsync(originalId), await filings.FindByIdAsync(amendedId));
        }, commit: false);

        // Assert
        var body = handler.CallsTo("v1.7.3/Form941X/Create").Single().Body["Form941XRecords"][0];

        Assert.Equal(("FORM941X", "Q4", "01/18/2027"), ((string)body["ReturnHeader"]["ReturnType"], (string)body["ReturnHeader"]["Qtr"], (string)body["ReturnHeader"]["ErrorsDisDate"]));
        Assert.NotNull(body["ReturnHeader"]["SignatureDetails"]["OnlineSignaturePIN"]["PIN"]);
        Assert.Equal(100, (decimal)body["ReturnData"]["Form941X"]["TotalAmt"]);
        Assert.Equal((EFileSubmissionStatus.Accepted, PayrollFilingStatus.Amended, PayrollFilingStatus.Filed), (accepted.Status, original.Status, filing.Status));
    }

    private static (JsonObject Form, List<string> Problems, JsonObject Data) Write(Dictionary<string, decimal> changes, Dictionary<string, string> choices)
    {
        var amended = new PayrollFiling { Form = UnitedStatesTaxForms.Form941, Year = 2026, Quarter = 1, AmendsId = "filed", Boxes = new(_filed, StringComparer.Ordinal) };

        foreach (var (box, amount) in changes)
        {
            amended.Boxes[box] = amount;
        }

        var problems = new List<string>();
        var lines = Form941XLines.List(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941), new PayrollFiling { Boxes = _filed }, amended);
        var employer = TaxBanditsReturnWriterTests.Employer();
        var body = new TaxBanditsCorrectionWriter(amended, lines, Choices(choices, "2026-06-15"), problems, new PassThroughStringLocalizer<TaxBanditsCorrectionWriter>())
            .Write(employer, new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT", Pin = "protected" });
        var data = body["Form941XRecords"][0]["ReturnData"].AsObject();

        return (data["Form941X"].AsObject(), problems, data);
    }

    private static Dictionary<string, string> Choices(Dictionary<string, string> changes, string foundOn)
    {
        var choices = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TaxBanditsOptions.FoundOn] = foundOn,
            [TaxBanditsOptions.Explanation] = "A bonus was left out.",
            [TaxBanditsOptions.WageStatementsFiled] = bool.TrueString,
        };

        foreach (var (name, value) in changes)
        {
            choices[name] = value;
        }

        return choices;
    }
}
