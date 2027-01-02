using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Deployments;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The quote fields of an estimate go through the Estimates deployment and recipe steps unchanged: options, recurring
/// terms, costs, totals, approval, the evidence of the acceptance, conversions and the opportunity.
/// </summary>
public sealed class EstimateQuoteRecipeTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task ExportThenImport_KeepsTheQuoteFields()
    {
        // Arrange: an accepted quote with an opportunity, an acceptance and a conversion.
        await using var source = await InvoicingTestHarness.CreateAsync();
        var quote = EstimateQuoteTests.Kit.Quote();
        quote.Lines[0].EstimateOptions = new EstimateLineOptions { UnitCost = 60m };
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(source, quote);
        await source.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IEstimateStore>();
            var stored = await store.FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);
            stored.OpportunityId = "opp-1";
            stored.MarginApproval = new EstimateMarginApproval { Status = EstimateApprovalStatus.Approved, OfferHash = "offer", DecidedBy = "sam" };
            await store.UpdateAsync(stored, TestContext.Current.CancellationToken);

            return true;
        });
        await EstimateQuoteTests.Kit.RunAsync(source, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));
        await EstimateQuoteTests.Kit.RunAsync(source, commands => commands.AcceptAsync(estimate.ItemId, new() { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));
        var exported = await source.InScopeAsync(async services => InvoicingDocumentExport.Export(await services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken)));
        await using var target = await InvoicingTestHarness.CreateAsync();

        // Act
        var result = await target.InScopeAsync(services => services.GetRequiredService<InvoicingDocumentImporter>().ImportEstimatesAsync([(JsonObject)exported.DeepClone()], services.GetRequiredService<IEstimateStore>(), TestContext.Current.CancellationToken));
        var imported = await target.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());
        var original = await source.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.Equal((1, 0), (result.Imported, result.Errors.Count));
        Assert.Equal("opp-1", imported.OpportunityId);
        Assert.NotNull(original.GetAcceptanceEvidence()?.DocumentSha256);
        Assert.Equal(original.GetAcceptanceEvidence().DocumentSha256, imported.GetAcceptanceEvidence().DocumentSha256);
        Assert.Equal(original.MonthlyRecurringTotal, imported.MonthlyRecurringTotal);
        Assert.Equal(EstimateRecurringFrequency.Year, imported.Lines.Single(line => line.Id == "backup").EstimateOptions.Recurrence.Frequency);
        Assert.Equal((true, false), (imported.Lines.Single(line => line.Id == "opt-out").EstimateOptions.Optional, imported.Lines.Single(line => line.Id == "opt-out").EstimateOptions.Selected));
        Assert.Equal(60m, imported.Lines[0].EstimateOptions.UnitCost);
        Assert.Equal((EstimateApprovalStatus.Approved, "offer", "sam"), (imported.MarginApproval.Status, imported.MarginApproval.OfferHash, imported.MarginApproval.DecidedBy));
        Assert.Equal(original.Conversions.Count, imported.Conversions.Count);
    }
}
