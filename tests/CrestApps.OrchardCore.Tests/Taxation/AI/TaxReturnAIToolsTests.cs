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
/// The sales tax return tools act as the signed-in caller with the Tax Returns page's permissions, and do what its
/// buttons do: list the periods, read, prepare, mark ready and back, mark filed, amend, record and remove payments, and
/// delete a draft with no payment. The registration number (the business's tax id) is never written out.
/// </summary>
public sealed class TaxReturnAIToolsTests
{
    private static readonly string Manage = TaxationPermissions.ManageTaxReturns.Name;
    private static readonly string File = TaxationPermissions.FileTaxReturns.Name;

    [Fact]
    public async Task Tools_RefuseACallerWhoIsNotSignedIn_OrLacksThePermission()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness, ready: true);

        // Act
        var anonymous = await InvokeAsync(harness, new ListTaxReturnPeriodsTool(), [], Anonymous());
        var noPermission = await InvokeAsync(harness, new ListTaxReturnPeriodsTool(), [], Caller("ViewContent"));
        var manageOnly = await InvokeAsync(harness, new MarkTaxReturnFiledTool(), new() { ["taxReturn"] = id, ["filedOn"] = "2026-11-02" }, Caller(Manage));

        // Assert
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, noPermission);
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, manageOnly);
        Assert.Equal(TaxReturnStatus.Ready, (await FindAsync(harness, id)).Status);
    }

    [Fact]
    public async Task ListTaxReturnPeriods_ListsTheYearsMonths_WithTheDueDate_AndThePreparedReturn()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness);

        // Act
        var result = await InvokeAsync(harness, new ListTaxReturnPeriodsTool(), new() { ["year"] = 2026 }, Caller(Manage));

        // Assert
        var periods = JsonElement.Parse(result).GetProperty("periods").EnumerateArray().ToList();
        var october = periods.Single(period => period.GetProperty("period").GetString() == "2026-10");
        var september = periods.Single(period => period.GetProperty("period").GetString() == "2026-09");

        Assert.Equal(12, periods.Count);
        Assert.Equal("2026-11-20", october.GetProperty("dueDate").GetString());
        Assert.False(october.GetProperty("overdue").GetBoolean());
        Assert.Equal(id, october.GetProperty("taxReturn").GetProperty("id").GetString());
        Assert.Equal("draft", october.GetProperty("taxReturn").GetProperty("status").GetString());
        Assert.True(september.GetProperty("overdue").GetBoolean());
        Assert.DoesNotContain(RegistrationNumber, result);
    }

    [Fact]
    public async Task PrepareTaxReturn_PreparesADraft_FromThePeriodsFigures()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act
        var result = await InvokeAsync(harness, new PrepareTaxReturnTool(), new() { ["registration"] = "Michigan sales tax", ["period"] = "2026-10" }, Caller(Manage));

        // Assert
        var json = JsonElement.Parse(result);
        var id = json.GetProperty("taxReturn").GetProperty("id").GetString();
        var stored = await FindAsync(harness, id);

        Assert.True(json.GetProperty("prepared").GetBoolean());
        Assert.Equal(TaxReturnStatus.Draft, stored.Status);
        Assert.Equal("2026-10", stored.PeriodKey);
        Assert.Contains(json.GetProperty("taxReturn").GetProperty("totals").EnumerateArray(), total => total.GetProperty("kind").GetString() == TaxReturnLineKinds.TaxableSales && total.GetProperty("tax").GetDecimal() == 60m);
        Assert.DoesNotContain(RegistrationNumber, result);
    }

    [Fact]
    public async Task PrepareTaxReturn_RefusesAPeriodItCannotRead()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act
        var result = await InvokeAsync(harness, new PrepareTaxReturnTool(), new() { ["registration"] = RegistrationId, ["period"] = "October" }, Caller(Manage));

        // Assert
        Assert.StartsWith("Nothing was prepared", result);
    }

    [Fact]
    public async Task SetTaxReturnReady_MarksReady_ThenBackToDraft()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness);

        // Act
        await InvokeAsync(harness, new SetTaxReturnReadyTool(), new() { ["taxReturn"] = id, ["ready"] = true }, Caller(Manage));
        var ready = (await FindAsync(harness, id)).Status;
        await InvokeAsync(harness, new SetTaxReturnReadyTool(), new() { ["taxReturn"] = id, ["ready"] = false }, Caller(Manage));
        var draft = (await FindAsync(harness, id)).Status;

        // Assert
        Assert.Equal(TaxReturnStatus.Ready, ready);
        Assert.Equal(TaxReturnStatus.Draft, draft);
    }

    [Fact]
    public async Task MarkTaxReturnFiled_FilesAReadyReturn_AndRefusesADraft()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness);

        // Act
        var refused = await InvokeAsync(harness, new MarkTaxReturnFiledTool(), new() { ["taxReturn"] = id, ["filedOn"] = "2026-11-02" }, Caller(File));
        await InvokeAsync(harness, new SetTaxReturnReadyTool(), new() { ["taxReturn"] = id, ["ready"] = true }, Caller(Manage));
        var filed = await InvokeAsync(harness, new MarkTaxReturnFiledTool(), new() { ["taxReturn"] = id, ["filedOn"] = "2026-11-02", ["confirmationNumber"] = "MI-CONF-7" }, Caller(File));

        // Assert
        var stored = await FindAsync(harness, id);

        Assert.StartsWith("Nothing was recorded: the return is a draft", refused);
        Assert.True(JsonElement.Parse(filed).GetProperty("filed").GetBoolean());
        Assert.Equal(TaxReturnStatus.Filed, stored.Status);
        Assert.Equal(new DateOnly(2026, 11, 2), stored.FiledOn);
        Assert.Equal("MI-CONF-7", stored.ConfirmationNumber);
    }

    [Fact]
    public async Task RecordTaxReturnPayment_RecordsOnce_AndRemoveTaxReturnPaymentTakesItBack()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness, ready: true);
        var payment = new Dictionary<string, object> { ["taxReturn"] = id, ["amount"] = 63m, ["paidOn"] = "2026-11-02", ["reference"] = "ACH-1" };

        // Act
        var first = await InvokeAsync(harness, new RecordTaxReturnPaymentTool(), payment, Caller(File));
        var again = await InvokeAsync(harness, new RecordTaxReturnPaymentTool(), payment, Caller(File));
        var recorded = await FindAsync(harness, id);
        var paymentId = JsonElement.Parse(first).GetProperty("paymentId").GetString();
        await InvokeAsync(harness, new RemoveTaxReturnPaymentTool(), new() { ["taxReturn"] = id, ["paymentId"] = paymentId }, Caller(File));
        var removed = await FindAsync(harness, id);

        // Assert
        Assert.Equal(63m, Assert.Single(recorded.Payments).Amount);
        Assert.StartsWith("Nothing was recorded again", again);
        Assert.Empty(removed.Payments);
    }

    [Fact]
    public async Task AmendTaxReturn_StartsADraftAmendment_OfAFiledReturn()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness, ready: true);
        await InvokeAsync(harness, new MarkTaxReturnFiledTool(), new() { ["taxReturn"] = id, ["filedOn"] = "2026-11-02" }, Caller(File));

        // Act
        var result = await InvokeAsync(harness, new AmendTaxReturnTool(), new() { ["taxReturn"] = id }, Caller(File));

        // Assert
        var amendmentId = JsonElement.Parse(result).GetProperty("amendment").GetProperty("id").GetString();
        var amendment = await FindAsync(harness, amendmentId);

        Assert.NotEqual(id, amendmentId);
        Assert.Equal((TaxReturnStatus.Draft, 1, id), (amendment.Status, amendment.Amendment, amendment.AmendsId));
    }

    [Fact]
    public async Task DeleteTaxReturn_RemovesADraft_AndKeepsAReadyReturn()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var ready = await PrepareOctoberAsync(harness, ready: true);
        var draft = await harness.RunAsync(async services => (await services.GetRequiredService<ITaxReturnService>().PrepareAsync(RegistrationId, "2026-09", false, Caller(Manage))).Return.ItemId);

        // Act
        var kept = await InvokeAsync(harness, new DeleteTaxReturnTool(), new() { ["taxReturn"] = ready }, Caller(Manage));
        var deleted = await InvokeAsync(harness, new DeleteTaxReturnTool(), new() { ["taxReturn"] = draft }, Caller(Manage));

        // Assert
        Assert.StartsWith("Nothing was deleted: only a draft with no payment", kept);
        Assert.True(JsonElement.Parse(deleted).GetProperty("deleted").GetBoolean());
        Assert.NotNull(await FindAsync(harness, ready));
        Assert.Null(await FindAsync(harness, draft));
    }

    [Fact]
    public async Task GetTaxReturn_ReadsTheFigures_AndNeverTheRegistrationNumber()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var id = await PrepareOctoberAsync(harness, ready: true);

        // Act
        var result = await InvokeAsync(harness, new GetTaxReturnTool(), new() { ["taxReturn"] = id }, Caller(Manage));

        // Assert
        var json = JsonElement.Parse(result);

        Assert.Equal("ready", json.GetProperty("status").GetString());
        Assert.True(json.GetProperty("hasRegistrationNumber").GetBoolean());
        Assert.Equal("2026-11-20", json.GetProperty("dueDate").GetString());
        Assert.Contains(json.GetProperty("eFilingWays").EnumerateArray(), way => way.GetProperty("manual").GetBoolean());
        Assert.DoesNotContain(RegistrationNumber, result);
    }

    [Fact]
    public void TaxReturnRules_RemoveOnlyADraftWithNoPayment()
    {
        // Assert
        Assert.True(TaxReturnRules.CanDelete(new TaxReturn { Status = TaxReturnStatus.Draft }));
        Assert.False(TaxReturnRules.CanDelete(new TaxReturn { Status = TaxReturnStatus.Ready }));
        Assert.False(TaxReturnRules.CanDelete(new TaxReturn { Status = TaxReturnStatus.Draft, Payments = [new TaxReturnPayment { Amount = 1m }] }));
    }
}
