using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Estimates as quotes: sections, recurring lines kept out of the one-time totals and added up per frequency, and an
/// invoice made of the one-time lines only.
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
            await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), [], estimate, new InvoicingSettings(), issueDate: null, TestContext.Current.CancellationToken);

            return true;
        });

        // Assert: 2 x 100 + 30; what comes back every month or year is not in it.
        Assert.Equal(230m, estimate.Totals.Total);
        Assert.Equal(
            [(EstimateRecurringFrequency.Month, 750m), (EstimateRecurringFrequency.Year, 1200m)],
            estimate.RecurringTotals.Select(total => (total.Frequency, total.Total)));
        Assert.Equal(850m, estimate.MonthlyRecurringTotal);
    }

    [Fact]
    public async Task Convert_Full_InvoicesTheOneTimeLinesOnly()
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
        Assert.DoesNotContain(invoice.Lines, line => line.Kind == DocumentLineKind.Recurring);
        Assert.All(invoice.Lines, line => Assert.Null(line.EstimateOptions));
    }

    [Fact]
    public void Sections_SplitAtHeadings_WithTheMainSectionFirst()
    {
        // Arrange
        var estimate = Kit.Quote();

        // Act
        var sections = EstimateSections.Of(estimate);

        // Assert
        Assert.Equal([EstimateSections.MainSectionId, "services"], sections.Select(section => section.Id));
        Assert.Equal(["hw", "setup"], sections[0].Lines.Select(line => line.Id));
        Assert.Equal((null, "Agreement"), (sections[0].ConversionTarget, sections[1].ConversionTarget));
    }

    internal static class Kit
    {
        // Hardware 2 x 100 and setup 30; managed services 10 x 75 a month and 1,200 a year, to become an agreement.
        public static Estimate Quote()
            => new()
            {
                Currency = "USD",
                BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-1"), Contact = new ContactInfo { Name = "Fabrikam Ltd." } },
                Lines =
                [
                    new DocumentLine { Id = "hw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 2m, UnitPrice = 100m },
                    new DocumentLine { Id = "setup", Kind = DocumentLineKind.Item, Name = "Setup", Quantity = 1m, UnitPrice = 30m },
                    new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services", Quantity = 0m, EstimateOptions = new EstimateLineOptions { ConversionTarget = "Agreement" } },
                    new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month, TermMonths = 12 } } },
                    new DocumentLine { Id = "backup", Kind = DocumentLineKind.Recurring, Name = "Backup", Quantity = 1m, UnitPrice = 1200m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Year } } },
                ],
            };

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
