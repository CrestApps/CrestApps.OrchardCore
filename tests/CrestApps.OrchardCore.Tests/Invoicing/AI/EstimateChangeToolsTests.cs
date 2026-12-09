using System.Text.Json;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The estimate change tools do what the estimate pages do: a draft is changed or deleted, a sent estimate is canceled,
/// revised, or marked accepted or declined, each with Manage estimates. A sent estimate is never changed or deleted.
/// </summary>
public sealed class EstimateChangeToolsTests
{
    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task UpdateDraftEstimate_IsRefused_WithoutThePermission_OrNotSignedIn()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);
        var values = new Dictionary<string, object> { ["estimate"] = estimate.ItemId, ["reference"] = "PO-9" };

        // Act
        var denied = await _context.InvokeAsync(harness, new UpdateDraftEstimateTool(), values, InvoicingCreditToolContext.AllBut(InvoicingPermissions.ManageEstimates));
        var nobody = await _context.InvokeAsync(harness, new UpdateDraftEstimateTool(), values, signedIn: false);

        // Assert
        Assert.Contains("not allowed", denied, StringComparison.Ordinal);
        Assert.Contains("not allowed", nobody, StringComparison.Ordinal);
        Assert.Null((await FindAsync(harness, estimate.ItemId)).Reference);
    }

    [Fact]
    public async Task UpdateDraftEstimate_ReplacesTheLines_AndKeepsWhatWasNotGiven()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);

        // Act
        var answer = await _context.InvokeAsync(harness, new UpdateDraftEstimateTool(), new()
        {
            ["estimate"] = estimate.ItemId,
            ["expiryDate"] = "2026-12-31",
            ["lines"] = JsonSerializer.SerializeToElement(new object[] { new { description = "Design", quantity = 3m, unitPrice = 40m } }),
        });

        // Assert
        var stored = await FindAsync(harness, estimate.ItemId);

        Assert.Equal(120m, JsonElement.Parse(answer).GetProperty("total").GetDecimal());
        Assert.Equal(["Design"], stored.Lines.Select(line => line.Name));
        Assert.Equal(new DateOnly(2026, 12, 31), stored.ExpiryDate);
        Assert.Equal(("USD", "Fabrikam Ltd."), (stored.Currency, stored.BillTo.Contact.Name));
    }

    [Fact]
    public async Task SentEstimate_IsNeitherChanged_NorDeleted()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);
        await _context.InvokeAsync(harness, new SendEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Act
        var changed = await _context.InvokeAsync(harness, new UpdateDraftEstimateTool(), new() { ["estimate"] = estimate.ItemId, ["reference"] = "X" });
        var deleted = await _context.InvokeAsync(harness, new DeleteDraftEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Assert
        Assert.StartsWith("Nothing was changed: the estimate is sent", changed);
        Assert.StartsWith("Nothing was deleted: a sent estimate can't be deleted", deleted);
        Assert.NotNull(await FindAsync(harness, estimate.ItemId));
    }

    [Fact]
    public async Task DeleteDraftEstimate_DeletesADraft()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);

        // Act
        var answer = await _context.InvokeAsync(harness, new DeleteDraftEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Assert
        Assert.True(JsonElement.Parse(answer).GetProperty("deleted").GetBoolean());
        Assert.Null(await FindAsync(harness, estimate.ItemId));
    }

    [Fact]
    public async Task CancelEstimate_WithdrawsASentEstimate_WithItsReason()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);
        await _context.InvokeAsync(harness, new SendEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Act
        var noReason = await _context.InvokeAsync(harness, new CancelEstimateTool(), new() { ["estimate"] = estimate.ItemId, ["reason"] = " " });
        var answer = await _context.InvokeAsync(harness, new CancelEstimateTool(), new() { ["estimate"] = estimate.ItemId, ["reason"] = "Customer chose another vendor." });

        // Assert
        Assert.StartsWith("Nothing was canceled: give the reason", noReason);
        Assert.Equal("canceled", JsonElement.Parse(answer).GetProperty("status").GetString());
        Assert.Equal(EstimateStatus.Canceled, (await FindAsync(harness, estimate.ItemId)).Status);
    }

    [Theory]
    [InlineData("accepted", EstimateStatus.Accepted)]
    [InlineData("declined", EstimateStatus.Declined)]
    public async Task RecordEstimateDecision_RecordsTheCustomersAnswer(string decision, EstimateStatus expected)
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);
        await _context.InvokeAsync(harness, new SendEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Act
        var answer = await _context.InvokeAsync(harness, new RecordEstimateDecisionTool(), new()
        {
            ["estimate"] = estimate.ItemId,
            ["decision"] = decision,
            ["name"] = "Dana Fabrikam",
            ["reason"] = "Too expensive.",
        });

        // Assert
        Assert.Equal(JsonNamingPolicy.CamelCase.ConvertName(expected.ToString()), JsonElement.Parse(answer).GetProperty("status").GetString());
        Assert.Equal(expected, (await FindAsync(harness, estimate.ItemId)).Status);
    }

    [Fact]
    public async Task ReviseEstimate_StartsADraftRevision_OfASentEstimate()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var estimate = await InvoicingCreditToolContext.CreateEstimateAsync(harness);
        await _context.InvokeAsync(harness, new SendEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Act
        var answer = await _context.InvokeAsync(harness, new ReviseEstimateTool(), new() { ["estimate"] = estimate.ItemId });

        // Assert
        var revisionId = JsonElement.Parse(answer).GetProperty("revisionId").GetString();
        var revision = await FindAsync(harness, revisionId);

        Assert.NotEqual(estimate.ItemId, revisionId);
        Assert.Equal(EstimateStatus.Draft, revision.Status);
    }

    private static Task<InvoicingTestHarness> CreateHarnessAsync()
        => InvoicingTestHarness.CreateAsync(configureServices: services =>
        {
            services.AddScoped<SignedTokenService>();
            services.AddScoped<SiteUrlGenerator>();
            services.AddSingleton(Mock.Of<LinkGenerator>());
        });

    private static Task<Estimate> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());
}
