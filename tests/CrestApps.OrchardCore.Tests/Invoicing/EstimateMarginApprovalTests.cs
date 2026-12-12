using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Commerce.Stores;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The margin of an estimate and its approval (WP07-T02, plan M10): an estimate whose margin is below, or whose discount
/// is above, the thresholds of the settings waits for approval before it is sent, someone other than whoever submitted it
/// decides, and a change to the offer after approval needs approval again.
/// </summary>
public sealed class EstimateMarginApprovalTests
{
    [Fact]
    public async Task LowMargin_RequiresApproval()
    {
        // Arrange: a margin below 30% needs approval; the firewall costs 90 of its 100.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, Kit.Firewall(unitCost: 90m));

        // Act
        var refused = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));
        var submitted = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SubmitForApprovalAsync(estimate.ItemId, "pat", TestContext.Current.CancellationToken));
        var selfApproved = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DecideApprovalAsync(estimate.ItemId, true, "pat", null, TestContext.Current.CancellationToken));
        var approved = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DecideApprovalAsync(estimate.ItemId, true, "sam", "Strategic account", TestContext.Current.CancellationToken));
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(refused.NeedsApproval);
        Assert.False(refused.Succeeded);
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal((EstimateStatus.PendingApproval, 10m), (submitted.Estimate.Status, submitted.Estimate.MarginApproval.MarginPercent));
        Assert.False(selfApproved.Succeeded);
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal((EstimateStatus.Draft, EstimateApprovalStatus.Approved, "sam"), (approved.Estimate.Status, approved.Estimate.MarginApproval.Status, approved.Estimate.MarginApproval.DecidedBy));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.Equal(EstimateStatus.Sent, sent.Estimate.Status);
    }

    [Fact]
    public async Task ChangedAfterApproval_NeedsApprovalAgain()
    {
        // Arrange: approved at a price of 100, then cut to 95.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, Kit.Firewall(unitCost: 90m));
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SubmitForApprovalAsync(estimate.ItemId, "pat", TestContext.Current.CancellationToken));
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DecideApprovalAsync(estimate.ItemId, true, "sam", null, TestContext.Current.CancellationToken));
        await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var stored = await manager.FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);
            stored.Lines[0].UnitPrice = 95m;
            await manager.UpdateAsync(stored, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(sent.NeedsApproval);
    }

    [Fact]
    public async Task HighDiscount_RequiresApproval_AndARejectionNeedsANote()
    {
        // Arrange: discounts above 15% need approval; the line is 20% off.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MaximumDiscountPercent = 15m }));
        var quote = Kit.Firewall(unitCost: 10m);
        quote.Lines[0].DiscountPercent = 20m;
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SubmitForApprovalAsync(estimate.ItemId, "pat", TestContext.Current.CancellationToken));

        // Act
        var silent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DecideApprovalAsync(estimate.ItemId, false, "sam", null, TestContext.Current.CancellationToken));
        var rejected = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DecideApprovalAsync(estimate.ItemId, false, "sam", "Too deep", TestContext.Current.CancellationToken));

        // Assert
        Assert.False(silent.Succeeded);
        Assert.Equal((EstimateStatus.Draft, EstimateApprovalStatus.Rejected, "Too deep"), (rejected.Estimate.Status, rejected.Estimate.MarginApproval.Status, rejected.Estimate.MarginApproval.Note));
        Assert.Equal(20m, rejected.Estimate.MarginApproval.DiscountPercent);
    }

    [Fact]
    public void Margin_CountsChosenLinesAgainstTheirCost()
    {
        // Arrange: 2 x 100 at a cost of 60 each, and an option left out.
        var estimate = Kit.Firewall(unitCost: 60m);
        estimate.Lines.Add(new DocumentLine { Id = "opt", Name = "Left out", Quantity = 1m, UnitPrice = 500m, Net = 500m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false, UnitCost = 1m } });

        // Act
        var margin = DefaultEstimateMarginService.Compute(estimate);

        // Assert
        Assert.Equal((200m, 120m, 80m, 40m, 0), (margin.Revenue, margin.Cost, margin.Margin, margin.MarginPercent, margin.LinesWithoutCost));
    }

    private static class Kit
    {
        public static Estimate Firewall(decimal unitCost)
            => new()
            {
                Currency = "USD",
                BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Fabrikam Ltd." } },
                Lines =
                [
                    new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 2m, UnitPrice = 100m, Net = 200m, EstimateOptions = new EstimateLineOptions { UnitCost = unitCost } },
                ],
            };

        public static void UseSettings(IServiceCollection services, EstimateApprovalSettings settings)
        {
            var site = new SiteSettings();
            site.Put(new InvoicingSettings());
            site.Put(new StoreProfileSettings { Name = "Contoso Supplies", Email = "billing@contoso.example" });
            site.Put(settings);

            services.AddSingleton(Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site)));
        }
    }
}
