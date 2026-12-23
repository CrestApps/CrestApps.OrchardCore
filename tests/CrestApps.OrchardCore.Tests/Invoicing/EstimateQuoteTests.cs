using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Estimates;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Estimates as quotes: sections with optional lines, recurring lines kept out of the one-time totals and added up per
/// frequency, labor lines priced by the rate cards, and an invoice made of the one-time lines in the offer only.
/// </summary>
public sealed class EstimateQuoteTests
{
    [Fact]
    public async Task RecurringLines_AreTotaledPerFrequency_ApartFromTheOneTimeLines()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = Kit.Quote();

        // Act
        await harness.InScopeAsync(async services =>
        {
            await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), estimate, new InvoicingSettings(), null, TestContext.Current.CancellationToken);

            return true;
        });

        // Assert: 2 x 100 + the chosen option 30; what comes back every month or year is not in it.
        Assert.Equal(230m, estimate.Totals.Total);
        Assert.Equal(
            [(EstimateRecurringFrequency.Month, 750m), (EstimateRecurringFrequency.Year, 1200m)],
            estimate.RecurringTotals.Select(total => (total.Frequency, total.Total)));
        Assert.Equal(850m, estimate.MonthlyRecurringTotal);
    }

    [Fact]
    public async Task OptionalLinesSelected_TotalsCorrect()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = Kit.Quote();
        var everything = Kit.Quote();

        foreach (var line in everything.Lines.Where(line => line.EstimateOptions?.Optional == true))
        {
            line.EstimateOptions.Selected = true;
        }

        // Act
        await harness.InScopeAsync(async services =>
        {
            foreach (var quote in new[] { estimate, everything })
            {
                await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), [], quote, new InvoicingSettings(), issueDate: null, TestContext.Current.CancellationToken);
            }

            return true;
        });

        // Assert: the option left out (50) and the section left out (500) are not in the total, but have their amounts.
        Assert.Equal((230m, 780m), (estimate.Totals.Total, everything.Totals.Total));
        Assert.Equal((50m, 500m), (Kit.Line(estimate, "opt-out").Net, Kit.Line(estimate, "extra").Net));
    }

    [Fact]
    public void OneTimeLines_LeaveOutTheHeadingOfASection_WithNothingToBillOnceUnderIt()
    {
        // Arrange: managed services recurs only, the optional section is left out, and of the last section only the
        // recurring line is in the offer.
        var estimate = Kit.Quote();
        estimate.Lines.Add(new DocumentLine { Id = "cloud", Kind = DocumentLineKind.Section, Name = "Cloud" });
        estimate.Lines.Add(new DocumentLine { Id = "hosting", Kind = DocumentLineKind.Recurring, Name = "Hosting", Quantity = 1m, UnitPrice = 40m });
        estimate.Lines.Add(new DocumentLine { Id = "migration", Kind = DocumentLineKind.Item, Name = "Migration", Quantity = 1m, UnitPrice = 900m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false } });

        // Act
        var before = EstimateSections.OneTimeLines(estimate).Select(line => line.Id).ToArray();
        Kit.Line(estimate, "migration").EstimateOptions.Selected = true;
        var after = EstimateSections.OneTimeLines(estimate).Select(line => line.Id).ToArray();

        // Assert
        Assert.Equal(["hw", "opt-in"], before);
        Assert.Equal(["hw", "opt-in", "cloud", "migration"], after);
        Assert.Equal(["ws", "backup", "hosting"], EstimateSections.RecurringLines(estimate).Select(line => line.Id));
        Assert.Equal(["opt-out", "extra"], EstimateSections.LeftOutLines(estimate).Select(line => line.Id));
    }

    [Fact]
    public async Task Convert_Full_InvoicesTheOneTimeLinesInTheOfferOnly()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await Kit.CreateAsync(harness, Kit.Quote());
        var sent = await Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Act
        var converted = await Kit.RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var invoice = await harness.FindInvoiceAsync(converted.Invoice.ItemId);

        // Assert
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.True(converted.Succeeded, string.Join(" ", converted.Errors));
        Assert.Equal(230m, invoice.Totals.Total);
        Assert.DoesNotContain(invoice.Lines, line => line.Kind == DocumentLineKind.Recurring || line.Name is "Left out" or "Extra");
        Assert.All(invoice.Lines, line => Assert.Null(line.EstimateOptions));
    }

    [Fact]
    public async Task LaborLine_PricedByTheRateCards_UnlessATypedPriceOverridesThem()
    {
        // Arrange: the role's rate is 150.00 an hour for the account.
        var rates = new Mock<IRateResolver>();
        rates.Setup(resolver => resolver.ResolveAsync(It.Is<RateRequest>(request => request.WorkRoleId == "role-tech" && request.Party.Id == "acc-1"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateResolution { BillRate = new RateAmount(150m, "USD"), SourceCardId = "card-1" });
        var pricer = new RatesEstimateLinePricer(rates.Object, Mock.Of<ILocalClock>());
        var estimate = new Estimate
        {
            Currency = "USD",
            IssueDate = new DateOnly(2026, 11, 16),
            BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-1") },
            Lines =
            [
                new DocumentLine { Id = "rated", Kind = DocumentLineKind.Labor, Name = "Onboarding", Quantity = 8m, EstimateOptions = new EstimateLineOptions { WorkRoleId = "role-tech" } },
                new DocumentLine { Id = "typed", Kind = DocumentLineKind.Labor, Name = "Project management", Quantity = 2m, UnitPrice = 99m, EstimateOptions = new EstimateLineOptions { WorkRoleId = "role-tech" } },
            ],
        };

        // Act
        await pricer.PriceAsync(estimate, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((150m, 150m, "card-1"), (estimate.Lines[0].UnitPrice, estimate.Lines[0].EstimateOptions.RatedUnitPrice, estimate.Lines[0].EstimateOptions.RateCardId));
        Assert.Equal(99m, estimate.Lines[1].UnitPrice);
    }

    [Fact]
    public void Sections_SplitAtHeadings_WithTheMainSectionFirst()
    {
        // Arrange
        var estimate = Kit.Quote();

        // Act
        var sections = EstimateSections.Of(estimate);

        // Assert
        Assert.Equal([EstimateSections.MainSectionId, "services", "extras"], sections.Select(section => section.Id));
        Assert.Equal(["hw", "opt-out", "opt-in"], sections[0].Lines.Select(line => line.Id));
        Assert.Equal(["hw", "opt-in"], sections[0].IncludedLines.Select(line => line.Id));
        Assert.Equal((true, true, false), (sections[0].IsIncluded, sections[1].IsIncluded, sections[2].IsIncluded));
        Assert.Equal((null, "Agreement"), (sections[0].ConversionTarget, sections[1].ConversionTarget));
    }

    internal static class Kit
    {
        // Hardware 2 x 100, an option left out (50) and one chosen (30); managed services 10 x 75 a month and 1,200 a
        // year, to become an agreement; an optional section left out (500).
        public static Estimate Quote()
            => new()
            {
                Currency = "USD",
                BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-1"), Contact = new ContactInfo { Name = "Fabrikam Ltd." } },
                Lines =
                [
                    new DocumentLine { Id = "hw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 2m, UnitPrice = 100m },
                    new DocumentLine { Id = "opt-out", Kind = DocumentLineKind.Item, Name = "Left out", Quantity = 1m, UnitPrice = 50m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false } },
                    new DocumentLine { Id = "opt-in", Kind = DocumentLineKind.Item, Name = "Chosen", Quantity = 1m, UnitPrice = 30m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = true } },
                    new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services", Quantity = 0m, EstimateOptions = new EstimateLineOptions { ConversionTarget = "Agreement" } },
                    new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month, TermMonths = 12 } } },
                    new DocumentLine { Id = "backup", Kind = DocumentLineKind.Recurring, Name = "Backup", Quantity = 1m, UnitPrice = 1200m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Year } } },
                    new DocumentLine { Id = "extras", Kind = DocumentLineKind.Section, Name = "Extras", Quantity = 0m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false } },
                    new DocumentLine { Id = "extra", Kind = DocumentLineKind.Item, Name = "Extra", Quantity = 1m, UnitPrice = 500m },
                ],
            };

        public static DocumentLine Line(Estimate estimate, string id)
            => estimate.Lines.Single(line => line.Id == id);

        public static Task<Estimate> CreateAsync(InvoicingTestHarness harness, Estimate quote)
            => harness.InScopeAsync(async services =>
            {
                var manager = services.GetRequiredService<IEstimateManager>();
                var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                estimate.Currency = quote.Currency;
                estimate.BillTo = quote.BillTo;
                estimate.Lines = quote.Lines;

                var validation = await manager.ValidateAsync(estimate, TestContext.Current.CancellationToken);

                Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

                return estimate;
            });

        public static Task<EstimateCommandResult> RunAsync(InvoicingTestHarness harness, Func<IEstimateCommandService, Task<EstimateCommandResult>> command)
            => harness.InScopeAsync(services => command(services.GetRequiredService<IEstimateCommandService>()));
    }
}
