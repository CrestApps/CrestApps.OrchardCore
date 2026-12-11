using System.Text.Json;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Taxation.AI.TaxationToolTestContext;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// The e-filing tools file a ready return through a channel with the permission its target provider checks, and record the
/// agency's answer to a return filed by hand, which marks the return filed.
/// </summary>
public sealed class EFilingAIToolsTests
{
    private static readonly string File = TaxationPermissions.FileTaxReturns.Name;

    [Fact]
    public async Task SubmitTaxReturnEFiling_RefusesACallerWhoCannotFile_AndADraft()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var draft = await PrepareOctoberAsync(harness);

        // Act
        var manageOnly = await InvokeAsync(harness, new SubmitTaxReturnEFilingTool(), new() { ["taxReturn"] = draft }, Caller(TaxationPermissions.ManageTaxReturns.Name));
        var notReady = await InvokeAsync(harness, new SubmitTaxReturnEFilingTool(), new() { ["taxReturn"] = draft }, Caller(File));

        // Assert
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, manageOnly);
        Assert.Equal("Nothing was filed: Mark the return ready to file first.", notReady);
    }

    [Fact]
    public async Task ManualFiling_BuildsTheFile_AndTheRecordedAcceptance_MarksTheReturnFiled()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness, ready: true);

        // Act
        var submitted = await InvokeAsync(harness, new SubmitTaxReturnEFilingTool(), new() { ["taxReturn"] = id, ["format"] = TaxReturnJsonEFileFormat.FormatName, ["channel"] = ManualEFileTransport.TransportName }, Caller(File));
        var check = await InvokeAsync(harness, new CheckEFilingStatusTool(), new() { ["submission"] = id }, Caller(File));
        var answered = await InvokeAsync(harness, new RecordEFilingAnswerTool(), new() { ["submission"] = id, ["accepted"] = true, ["confirmationNumber"] = "MI-77", ["filedOn"] = "2026-11-02" }, Caller(File));

        // Assert
        var submission = JsonElement.Parse(submitted).GetProperty("submission");
        var stored = await FindAsync(harness, id);

        Assert.Equal(("submitted", true), (submission.GetProperty("status").GetString(), submission.GetProperty("manual").GetBoolean()));
        Assert.StartsWith("Nothing was checked: the submission was filed by hand", check);
        Assert.True(JsonElement.Parse(answered).GetProperty("recorded").GetBoolean());
        Assert.Equal((TaxReturnStatus.Filed, "MI-77"), (stored.Status, stored.ConfirmationNumber));
    }

    [Fact]
    public async Task RecordEFilingAnswer_NeedsTheFilingDay_ForAnAcceptance()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act
        var result = await InvokeAsync(harness, new RecordEFilingAnswerTool(), new() { ["submission"] = "any", ["accepted"] = true }, Caller(File));

        // Assert
        Assert.Equal("Nothing was recorded: give the day the return was filed (filedOn).", result);
    }

    [Fact]
    public async Task SubmitTaxReturnEFiling_ListsTheWays_WhenThereIsMoreThanOne()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(services => services.AddSingleton<IEFileTransport, Gateway>());
        var id = await PrepareOctoberAsync(harness, ready: true);

        // Act
        var answer = await InvokeAsync(harness, new SubmitTaxReturnEFilingTool(), new() { ["taxReturn"] = id }, Caller(File));

        // Assert
        var json = JsonElement.Parse(answer);
        var channels = json.GetProperty("ways").EnumerateArray().Select(way => way.GetProperty("channel").GetString()).ToList();

        Assert.False(json.GetProperty("filed").GetBoolean());
        Assert.Contains(ManualEFileTransport.TransportName, channels);
        Assert.Contains(Gateway.TransportName, channels);
        Assert.Equal(TaxReturnStatus.Ready, (await FindAsync(harness, id)).Status);
    }

    [Fact]
    public async Task CheckEFilingStatus_RecordsTheAnswerOfAnAutomaticChannel()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(services => services.AddSingleton<IEFileTransport, Gateway>());
        var id = await PrepareOctoberAsync(harness, ready: true);
        await InvokeAsync(harness, new SubmitTaxReturnEFilingTool(), new() { ["taxReturn"] = id, ["format"] = TaxReturnJsonEFileFormat.FormatName, ["channel"] = Gateway.TransportName }, Caller(File));

        // Act
        var answer = await InvokeAsync(harness, new CheckEFilingStatusTool(), new() { ["submission"] = id }, Caller(File));

        // Assert
        var stored = await FindAsync(harness, id);

        Assert.Equal("accepted", JsonElement.Parse(answer).GetProperty("submission").GetProperty("status").GetString());
        Assert.Equal((TaxReturnStatus.Filed, "GW-9"), (stored.Status, stored.ConfirmationNumber));
    }

    // A state gateway that takes a return and gives the agency's answer when asked.
    private sealed class Gateway : IEFileTransport
    {
        public const string TransportName = "TestGateway";

        public string Name
            => TransportName;

        [System.Text.Json.Serialization.JsonIgnore]
        public global::OrchardCore.Localization.LocalizationSource DisplayName
            => global::OrchardCore.Localization.LocalizationSource.Create<Gateway>("State gateway");

        public bool IsManual
            => false;

        public bool SupportsTestSubmissions
            => false;

        public bool CanSend(EFileTarget target, string format)
            => true;

        public Task<EFileTransportResult> SendAsync(EFileSubmission submission, EFilePayload payload, CancellationToken cancellationToken = default)
            => Task.FromResult(new EFileTransportResult { Status = EFileSubmissionStatus.Submitted, ExternalId = "gw-1" });

        public Task<EFileTransportResult> CheckAsync(EFileSubmission submission, CancellationToken cancellationToken = default)
            => Task.FromResult(new EFileTransportResult { Status = EFileSubmissionStatus.Accepted, ConfirmationNumber = "GW-9", FiledOn = new DateOnly(2026, 11, 2) });
    }
}
