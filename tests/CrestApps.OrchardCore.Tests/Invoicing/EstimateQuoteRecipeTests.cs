using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Deployments;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The quote fields of an estimate (WP07) go through the Estimates deployment and recipe steps unchanged: options,
/// recurring terms, costs, totals, approval, signature, conversions and the opportunity.
/// </summary>
public sealed class EstimateQuoteRecipeTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task ExportThenImport_KeepsTheQuoteFields()
    {
        // Arrange: an accepted quote with an opportunity, a signature and a conversion.
        await using var source = await InvoicingTestHarness.CreateAsync();
        var quote = EstimateQuoteTests.Kit.Quote();
        quote.Lines[0].EstimateOptions = new EstimateLineOptions { UnitCost = 60m };
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(source, quote);
        await source.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IEstimateStore>();
            var stored = await store.FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);
            stored.OpportunityId = "opp-1";
            await store.UpdateAsync(stored, TestContext.Current.CancellationToken);

            return true;
        });
        await EstimateQuoteTests.Kit.RunAsync(source, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));
        await EstimateQuoteTests.Kit.RunAsync(source, commands => commands.AcceptAsync(estimate.ItemId, new() { Name = "Pat Doe", IpAddress = "203.0.113.9", Today = _today }, TestContext.Current.CancellationToken));
        var exported = await source.InScopeAsync(async services => InvoicingDocumentExport.Export(await services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken)));
        await using var target = await InvoicingTestHarness.CreateAsync();

        // Act
        var result = await target.InScopeAsync(services => services.GetRequiredService<InvoicingDocumentImporter>().ImportEstimatesAsync([(JsonObject)exported.DeepClone()], services.GetRequiredService<IEstimateStore>(), TestContext.Current.CancellationToken));
        var imported = await target.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());
        var original = await source.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.Equal((1, 0), (result.Imported, result.Errors.Count));
        Assert.Equal("opp-1", imported.OpportunityId);
        Assert.Equal(original.Signature.DocumentSha256, imported.Signature.DocumentSha256);
        Assert.Equal(EstimateDocumentHash.ComputeDocument(imported), imported.Signature.DocumentSha256);
        Assert.Equal(original.MonthlyRecurringTotal, imported.MonthlyRecurringTotal);
        Assert.Equal(60m, imported.Lines[0].EstimateOptions.UnitCost);
        Assert.Equal((EstimateRecurringFrequency.Year, true), (imported.Lines.Single(line => line.Id == "backup").EstimateOptions.Recurrence.Frequency, imported.Lines.Single(line => line.Id == "opt-out").EstimateOptions.Optional));
        Assert.Equal(original.Conversions.Count, imported.Conversions.Count);
    }
}
