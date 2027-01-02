using System.Globalization;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Commerce.Stores;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The margin of an estimate and its approval: an estimate whose margin is below, or whose discount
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
    public async Task AnotherProductAtTheApprovedPrice_NeedsApprovalAgain()
    {
        // Arrange: a firewall at a 10% margin is approved. Someone who can't see costs then puts another product on the same
        // line, with the same quantity, price and discount.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var quote = Kit.Firewall(unitCost: 90m);
        quote.Lines[0].ProductId = "product-a";
        quote.Lines[0].Sku = "FW-A";
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SubmitForApprovalAsync(estimate.ItemId, "pat", TestContext.Current.CancellationToken));
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DecideApprovalAsync(estimate.ItemId, true, "sam", null, TestContext.Current.CancellationToken));
        await Kit.EditLineAsync(harness, estimate.ItemId, row => (row.ProductId, row.Sku, row.Name) = ("product-b", "FW-B", "Bigger firewall"));

        // Act
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(sent.NeedsApproval);
        Assert.False(sent.Succeeded);
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Description")]
    [InlineData("TermMonths")]
    public void OfferHash_ChangesWithWhatTheLineSells(string field)
    {
        // Arrange
        var estimate = Kit.Firewall(unitCost: 90m);
        estimate.Lines[0].EstimateOptions.Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month, TermMonths = 36 };
        var approved = EstimateOfferHash.Compute(estimate);

        // Act
        switch (field)
        {
            case "Name": estimate.Lines[0].Name = "Another firewall"; break;
            case "Description": estimate.Lines[0].Description = "With five years of support."; break;
            default: estimate.Lines[0].EstimateOptions.Recurrence.TermMonths = 12; break;
        }

        // Assert
        Assert.NotEqual(approved, EstimateOfferHash.Compute(estimate));
    }

    [Fact]
    public async Task AnotherProductOnALineThatPassed_LosesTheOldCost_AndNeedsApproval()
    {
        // Arrange: a firewall at a 40% margin, which needs no approval, then another product on its line by someone who
        // can't see costs.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var quote = Kit.Firewall(unitCost: 60m);
        quote.Lines[0].ProductId = "product-a";
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);
        await Kit.EditLineAsync(harness, estimate.ItemId, row => row.ProductId = "product-b");

        // Act
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert: the cost of the first product says nothing about the second.
        Assert.True(sent.NeedsApproval);
        Assert.Null(sent.Estimate.Lines[0].EstimateOptions?.UnitCost);
    }

    [Fact]
    public async Task SameProductWithAnotherPrice_KeepsItsCost()
    {
        // Arrange: the price goes from 100 to 110; the product and its cost of 60 stay.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var quote = Kit.Firewall(unitCost: 60m);
        quote.Lines[0].ProductId = "product-a";
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);
        await Kit.EditLineAsync(harness, estimate.ItemId, row => row.UnitPrice = 110m);

        // Act
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.Equal(60m, sent.Estimate.Lines[0].EstimateOptions.UnitCost);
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

    [Fact]
    public async Task LineWithoutACost_NeedsApproval_InsteadOfCountingAsFullMargin()
    {
        // Arrange: a margin below 30% needs approval; the firewall makes 40%, and the installation has no cost at all.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var quote = Kit.Firewall(unitCost: 60m);
        quote.Lines.Add(new DocumentLine { Id = "install", Kind = DocumentLineKind.Item, Name = "Installation", Quantity = 1m, UnitPrice = 300m, Net = 300m });
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);

        // Act
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert: the unknown cost is not a 100% margin, so someone must approve it.
        Assert.True(sent.NeedsApproval);
        Assert.False(sent.Succeeded);
    }

    [Fact]
    public async Task OptionalLineThatLowersTheMargin_NeedsApproval()
    {
        // Arrange: a margin below 30% needs approval; the firewall makes 40%, and the customer may still add support that
        // makes 10% (500 at a cost of 450), which would bring the whole offer to 18.57%.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => Kit.UseSettings(services, new EstimateApprovalSettings { MinimumMarginPercent = 30m }));
        var quote = Kit.Firewall(unitCost: 60m);
        quote.Lines.Add(new DocumentLine { Id = "support", Kind = DocumentLineKind.Item, Name = "Premium support", Quantity = 1m, UnitPrice = 500m, Net = 500m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false, UnitCost = 450m } });
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, quote);

        // Act
        var sent = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(sent.NeedsApproval);
        Assert.False(sent.Succeeded);
    }

    [Fact]
    public void Margin_LowestMargin_AddsOnlyTheOptionsThatLowerIt()
    {
        // Arrange: the chosen firewall makes 40% (200 at 120); one option makes 10% (100 at 90), another 90% (100 at 10),
        // and an optional section not chosen makes 0% (100 at 100).
        var estimate = Kit.Firewall(unitCost: 60m);
        estimate.Lines.Add(new DocumentLine { Id = "thin", Name = "Thin", Quantity = 1m, UnitPrice = 100m, Net = 100m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false, UnitCost = 90m } });
        estimate.Lines.Add(new DocumentLine { Id = "rich", Name = "Rich", Quantity = 1m, UnitPrice = 100m, Net = 100m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false, UnitCost = 10m } });
        estimate.Lines.Add(new DocumentLine { Id = "extra", Kind = DocumentLineKind.Section, Name = "Extras", Quantity = 0m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false } });
        estimate.Lines.Add(new DocumentLine { Id = "cable", Name = "Cabling", Quantity = 1m, UnitPrice = 100m, Net = 100m, EstimateOptions = new EstimateLineOptions { UnitCost = 100m } });

        // Act
        var margin = DefaultEstimateMarginService.Compute(estimate);

        // Assert: 200 + 100 + 100 = 400 at 120 + 90 + 100 = 310 is 22.5%; the rich option is left out of the worst case.
        Assert.Equal((40m, 22.5m, 0), (margin.MarginPercent, margin.LowestMarginPercent, margin.LinesWithoutCost));
    }

    [Theory]
    [InlineData("JPY", "1001")]
    [InlineData("KWD", "1000.567")]
    [InlineData("BHD", "1000.567")]
    [InlineData("USD", "1000.57")]
    public void Margin_RoundsToTheCurrencysMinorUnit(string currency, string expected)
    {
        // Arrange: one line worth 1,000.5666.
        var estimate = new Estimate
        {
            Currency = currency,
            Lines = [new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 1000.5666m, Net = 1000.5666m, EstimateOptions = new EstimateLineOptions { UnitCost = 1000.5666m } }],
        };

        // Act
        var margin = DefaultEstimateMarginService.Compute(estimate);

        // Assert
        Assert.Equal((decimal.Parse(expected, CultureInfo.InvariantCulture), decimal.Parse(expected, CultureInfo.InvariantCulture), decimal.Parse(expected, CultureInfo.InvariantCulture)), (margin.Revenue, margin.Cost, margin.ListPrice));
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

        // Saves the estimate from its editor, with its first line changed, as someone who can't see costs.
        public static async Task EditLineAsync(InvoicingTestHarness harness, string estimateId, Action<InvoiceLineEditViewModel> change)
            => await harness.InScopeAsync(async services =>
            {
                var manager = services.GetRequiredService<IEstimateManager>();
                var estimate = await manager.FindByIdAsync(estimateId, TestContext.Current.CancellationToken);
                var model = new EstimateEditViewModel();

                EstimateDraftEditor.Build(estimate, model);
                change(model.Lines[0]);
                model.Lines[0].UnitCost = null;
                EstimateDraftEditor.Apply(model, estimate, canSeeCost: false);
                await manager.UpdateAsync(estimate, cancellationToken: TestContext.Current.CancellationToken);

                return true;
            });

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
