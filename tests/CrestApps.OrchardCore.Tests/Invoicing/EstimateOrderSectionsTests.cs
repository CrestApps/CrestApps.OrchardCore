using System.Globalization;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Orders.Estimates;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// A section of an estimate is paid with its order or on an invoice of the estimate, never on both: the invoice leaves out
/// what became an order, or becomes one as the estimate is accepted, with its share of the discounts; a section on an
/// invoice can't become an order; and when the order fails, staff see that the section is on neither.
/// </summary>
public sealed class EstimateOrderSectionsTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task TheInvoice_LeavesOutWhatIsOnAnOrder_AndTheHistoryNamesIt()
    {
        // Arrange: setup at $240, and 3 switches at $120 that became order 1001.
        var target = new OrderTarget();
        await using var harness = await CreateHarnessAsync(target);
        var estimate = await AcceptAsync(harness, Quote());

        // Act
        var made = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var again = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, estimate.ItemId);

        // Assert
        Assert.True(made.Succeeded, string.Join(" ", made.Errors));
        Assert.Equal(["Setup"], made.Invoice.Lines.Select(line => line.Name));
        Assert.Equal(240m, made.Invoice.Totals.Total);
        Assert.Equal(EstimateStatus.Invoiced, stored.Status);
        Assert.Contains(stored.History, entry => entry.Message.Contains("Hardware (order 1001)", StringComparison.Ordinal));
        Assert.True(again.AlreadyDone);
        Assert.Equal(made.Invoice.ItemId, again.Invoice.ItemId);
    }

    [Fact]
    public async Task WhenAllOfItIsOnAnOrder_NoInvoiceIsMade_AndItSaysWhy()
    {
        // Arrange: nothing but the switches, and $15 of shipping the order doesn't have.
        await using var harness = await CreateHarnessAsync(new OrderTarget());
        var quote = Quote();
        quote.Lines.RemoveAt(0);
        quote.Charges.Add(new DocumentCharge { Id = "ship", Kind = DocumentChargeKind.Shipping, Name = "Freight", Amount = 15m });
        var estimate = await AcceptAsync(harness, quote, EstimateConversion.Full);

        // Act
        var made = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, estimate.ItemId);

        // Assert
        Assert.False(made.Succeeded);
        var error = Assert.Single(made.Errors);
        Assert.Contains("Hardware (order 1001)", error, StringComparison.Ordinal);
        Assert.Contains("Freight", error, StringComparison.Ordinal);
        Assert.Empty(stored.InvoiceIds);
        Assert.Contains(stored.History, entry => entry.Message.StartsWith("No invoice was made", StringComparison.Ordinal) && entry.Message.Contains("Freight", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheInvoiceOfTheAcceptance_LeavesOutWhatBecomesAnOrder()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(new OrderTarget());

        // Act
        var accepted = await AcceptAsync(harness, Quote(), EstimateConversion.Full);
        var stored = await FindAsync(harness, accepted.ItemId);
        var invoice = await harness.FindInvoiceAsync(Assert.Single(stored.InvoiceIds));

        // Assert: with the order made, all of it is on an order or an invoice.
        Assert.Equal(["Setup"], invoice.Lines.Select(line => line.Name));
        Assert.Equal(240m, invoice.Totals.Total);
        Assert.Equal(EstimateConversionStatus.Done, Assert.Single(stored.Conversions).Status);
        Assert.Equal(EstimateStatus.Invoiced, stored.Status);
        Assert.Contains(stored.History, entry => entry.Message.StartsWith("Put on a draft invoice, without", StringComparison.Ordinal) && entry.Message.Contains("Hardware", StringComparison.Ordinal));
        Assert.Contains(stored.History, entry => entry.Message.StartsWith("Section Hardware (order 1001) became an order", StringComparison.Ordinal));
        Assert.Empty(EstimateOrders.GetNeitherOrderedNorInvoiced(stored, await PercentsAsync(harness, stored.ItemId)));
    }

    [Fact]
    public async Task WhenTheOrderCantBeMade_TheSectionIsShownOnNeither_AndCanBeInvoiced()
    {
        // Arrange: the switches are out of stock when the customer accepts.
        var target = new OrderTarget { Refusal = "24-port switch is out of stock." };
        await using var harness = await CreateHarnessAsync(target);
        var accepted = await AcceptAsync(harness, Quote(), EstimateConversion.Full);

        // Act
        var before = await FindAsync(harness, accepted.ItemId);
        var onNeither = EstimateOrders.GetNeitherOrderedNorInvoiced(before, await PercentsAsync(harness, before.ItemId));
        var rest = await RunAsync(harness, commands => commands.InvoiceProgressAsync(before.ItemId, new Dictionary<string, decimal> { ["switch"] = 100m }, TestContext.Current.CancellationToken));
        var after = await FindAsync(harness, accepted.ItemId);

        // Assert
        Assert.Equal(EstimateStatus.Accepted, before.Status);
        Assert.Equal("24-port switch is out of stock.", Assert.Single(before.Conversions).Error);
        Assert.Equal(["Hardware"], onNeither.Select(section => section.Title));
        Assert.True(rest.Succeeded, string.Join(" ", rest.Errors));
        Assert.Equal(360m, rest.Invoice.Totals.Total);
        Assert.Equal(EstimateStatus.Invoiced, after.Status);
        Assert.Empty(EstimateOrders.GetNeitherOrderedNorInvoiced(after, await PercentsAsync(harness, after.ItemId)));
    }

    [Fact]
    public async Task ASectionOnAnInvoice_CantBecomeAnOrder_UntilTheInvoiceIsVoid()
    {
        // Arrange: all of it is invoiced before the switches are ordered.
        var target = new OrderTarget();
        await using var harness = await CreateHarnessAsync(target);
        var estimate = await AcceptAsync(harness, Quote(convertTo: null));
        var made = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));

        // Act
        var onDraft = await OrderAsync(harness, estimate.ItemId);
        var issued = await harness.RunAsync(commands => commands.IssueAsync(made.Invoice.ItemId, TestContext.Current.CancellationToken));
        var onIssued = await OrderAsync(harness, estimate.ItemId);
        var voided = await harness.RunAsync(commands => commands.VoidAsync(made.Invoice.ItemId, "Ordered instead", TestContext.Current.CancellationToken));
        var onVoid = await OrderAsync(harness, estimate.ItemId);

        // Assert
        Assert.True(issued.Succeeded && voided.Succeeded, string.Join(" ", issued.Errors.Concat(voided.Errors)));
        Assert.Equal(600m, issued.Invoice.Totals.Total);
        Assert.Equal(EstimateConversionStatus.Failed, onDraft.Conversion.Status);
        Assert.Contains("on a draft invoice", onDraft.Conversion.Error, StringComparison.Ordinal);
        Assert.Equal(EstimateConversionStatus.Failed, onIssued.Conversion.Status);
        Assert.Contains($"on invoice {issued.Invoice.Number} already", onIssued.Conversion.Error, StringComparison.Ordinal);
        Assert.Equal(EstimateConversionStatus.Done, onVoid.Conversion.Status);
        Assert.Equal(1, target.Calls);
    }

    [Fact]
    public async Task ASectionThatBecameSomethingElse_StaysOnTheInvoice()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync(new OrderTarget { Name = "Project" });
        var estimate = await AcceptAsync(harness, Quote("Project"));

        // Act
        var made = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, estimate.ItemId);

        // Assert
        Assert.Equal(EstimateConversionStatus.Done, Assert.Single(stored.Conversions).Status);
        Assert.Equal(["Setup", "Hardware", "24-port switch"], made.Invoice.Lines.Select(line => line.Name));
        Assert.Equal(600m, made.Invoice.Totals.Total);
    }

    // The order is made at the price accepted, less the line's share of the discounts, so the invoice takes off the rest.
    [Theory]
    [InlineData(false, 240, 50, 10, "230.60", 554)]
    [InlineData(true, 240, 50, 10, "211.00", 505)]
    [InlineData(false, 100, 10, 0, "122.61", 510)]
    public async Task TheOrderAndTheInvoice_ComeToWhatTheCustomerAccepted(bool pricesIncludeTax, decimal setup, decimal amountOff, decimal percentOff, string invoiceTotal, decimal estimateTotal)
    {
        // Arrange: 10% tax on both lines, two discounts on the estimate and $15 of untaxed shipping.
        var target = new OrderTarget();
        await using var harness = await CreateHarnessAsync(target);
        var quote = Quote();
        quote.PricesIncludeTax = pricesIncludeTax;
        quote.Lines[0].UnitPrice = setup;
        quote.Charges.Add(new DocumentCharge { Id = "loyalty", Kind = DocumentChargeKind.Discount, Name = "Loyalty", Amount = amountOff });

        if (percentOff > 0m)
        {
            quote.Charges.Add(new DocumentCharge { Id = "season", Kind = DocumentChargeKind.Discount, Name = "Season", Percent = percentOff });
        }

        quote.Charges.Add(new DocumentCharge { Id = "ship", Kind = DocumentChargeKind.Shipping, Name = "Freight", Amount = 15m });

        foreach (var line in quote.Lines.Where(line => line.HasAmount))
        {
            line.Taxes = [new DocumentLineTax { Code = "VAT", Name = "VAT", Rate = 10m }];
        }

        // Act
        var estimate = await AcceptAsync(harness, quote, EstimateConversion.Full);
        var stored = await FindAsync(harness, estimate.ItemId);
        var invoice = await harness.FindInvoiceAsync(Assert.Single(stored.InvoiceIds));

        // Assert
        var ordered = pricesIncludeTax ? target.Amount : target.Amount * 1.1m;
        Assert.Equal(estimateTotal, stored.Totals.Total);
        Assert.Equal(decimal.Parse(invoiceTotal, CultureInfo.InvariantCulture), invoice.Totals.Total);
        Assert.Equal(estimateTotal, Math.Round(ordered, 2, MidpointRounding.AwayFromZero) + invoice.Totals.Total);
    }

    [Fact]
    public async Task PartsOfAnEstimate_TakeOffItsDiscountsOnce_AndNothingOfWhatIsOnAnOrder()
    {
        // Arrange: $10 off setup at $240 and switches at $360: $4 of it is the setup's.
        await using var harness = await CreateHarnessAsync(new OrderTarget());
        var quote = Quote();
        quote.Charges.Add(new DocumentCharge { Id = "loyalty", Kind = DocumentChargeKind.Discount, Name = "Loyalty", Amount = 10m });
        var estimate = await AcceptAsync(harness, quote);

        // Act
        var first = await RunAsync(harness, commands => commands.InvoiceProgressAsync(estimate.ItemId, new Dictionary<string, decimal> { ["setup"] = 33m }, TestContext.Current.CancellationToken));
        var ordered = await RunAsync(harness, commands => commands.InvoiceProgressAsync(estimate.ItemId, new Dictionary<string, decimal> { ["switch"] = 10m }, TestContext.Current.CancellationToken));
        var rest = await RunAsync(harness, commands => commands.InvoiceProgressAsync(estimate.ItemId, new Dictionary<string, decimal> { ["setup"] = 67m }, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, estimate.ItemId);

        // Assert
        Assert.True(first.Succeeded && rest.Succeeded, string.Join(" ", first.Errors.Concat(rest.Errors)));
        Assert.Equal((77.88m, 158.12m), (first.Invoice.Totals.Total, rest.Invoice.Totals.Total));
        Assert.False(ordered.Succeeded);
        Assert.Contains("Hardware (order 1001)", Assert.Single(ordered.Errors), StringComparison.Ordinal);
        Assert.Equal(EstimateStatus.Invoiced, stored.Status);
    }

    // What the customer paid before the work is a share of the whole estimate. It comes off the invoice up to what that is.
    [Fact]
    public async Task ADepositAboveWhatIsInvoiced_IsDeductedUpToIt()
    {
        // Arrange: 50% of $600, paid, and an invoice of the setup at $240.
        await using var harness = await CreateHarnessAsync(new OrderTarget());
        var quote = Quote();
        quote.DepositPercent = 50m;
        var estimate = await AcceptAsync(harness, quote, EstimateConversion.Deposit);
        var depositId = Assert.Single((await FindAsync(harness, estimate.ItemId)).InvoiceIds);
        await harness.RunAsync(commands => commands.IssueAsync(depositId, TestContext.Current.CancellationToken));
        await harness.InScopeAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var deposit = await invoices.FindByIdAsync(depositId, TestContext.Current.CancellationToken);

            deposit.AmountPaid = deposit.Totals.Total;
            await services.GetRequiredService<IInvoiceStore>().UpdateAsync(deposit, TestContext.Current.CancellationToken);

            return deposit;
        });

        // Act
        var made = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(made.Succeeded, string.Join(" ", made.Errors));
        Assert.Equal([240m, -240m], made.Invoice.Lines.Select(line => line.Total));
        Assert.Equal(0m, made.Invoice.Totals.Total);
    }

    private static Estimate Quote(string convertTo = "Order")
        => new()
        {
            Currency = "USD",
            BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } },
            Lines =
            [
                new DocumentLine { Id = "setup", Kind = DocumentLineKind.Service, Name = "Setup", Quantity = 1m, UnitPrice = 240m },
                new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", EstimateOptions = convertTo is null ? null : new EstimateLineOptions { ConversionTarget = convertTo } },
                new DocumentLine { Id = "switch", Kind = DocumentLineKind.Item, ProductId = "sw-24", Name = "24-port switch", Quantity = 3m, UnitPrice = 120m },
            ],
        };

    private static Task<InvoicingTestHarness> CreateHarnessAsync(OrderTarget target)
    {
        var records = new Mock<IRecordDirectory>();
        records.Setup(directory => directory.GetSummariesAsync(It.IsAny<IEnumerable<RecordRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<RecordRef> refs, CancellationToken _) => refs.ToDictionary(record => record, _ => new RecordSummary { Title = "1001" }));

        return InvoicingTestHarness.CreateAsync(configureServices: services =>
        {
            services.AddScoped<IEstimateConversionTarget>(_ => target);
            services.AddSingleton(records.Object);
        });
    }

    private static async Task<Estimate> AcceptAsync(InvoicingTestHarness harness, Estimate quote, EstimateConversion onAcceptance = EstimateConversion.None)
    {
        var id = await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var draft = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            draft.Currency = quote.Currency;
            draft.BillTo = quote.BillTo;
            draft.Lines = quote.Lines;
            draft.Charges = quote.Charges;
            draft.PricesIncludeTax = quote.PricesIncludeTax;
            draft.DepositPercent = quote.DepositPercent;
            draft.OnAcceptance = onAcceptance;
            await manager.CreateAsync(draft, TestContext.Current.CancellationToken);

            return draft.ItemId;
        });
        var sent = await RunAsync(harness, commands => commands.SendAsync(id, TestContext.Current.CancellationToken));

        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(id, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));

        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        return accepted.Estimate;
    }

    private static Task<EstimateCommandResult> OrderAsync(InvoicingTestHarness harness, string estimateId)
        => RunAsync(harness, commands => commands.ConvertSectionAsync(estimateId, "hardware", InvoicingConstants.OrderReferenceType, TestContext.Current.CancellationToken));

    private static Task<IReadOnlyDictionary<string, decimal>> PercentsAsync(InvoicingTestHarness harness, string estimateId)
        => harness.InScopeAsync(services => services.GetRequiredService<IEstimateCommandService>().GetInvoicedPercentsAsync(estimateId, TestContext.Current.CancellationToken));

    private static Task<EstimateCommandResult> RunAsync(InvoicingTestHarness harness, Func<IEstimateCommandService, Task<EstimateCommandResult>> command)
        => harness.InScopeAsync(services => command(services.GetRequiredService<IEstimateCommandService>()));

    private static Task<Estimate> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IEstimateManager>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());

    // Stands in for the target of Orders: it makes order 1001, at what the target of Orders charges for the lines.
    private sealed class OrderTarget : IEstimateConversionTarget
    {
        public string Name { get; init; } = InvoicingConstants.OrderReferenceType;

        public string Refusal { get; init; }

        public int Calls { get; private set; }

        public decimal Amount { get; private set; }

        public bool CanConvert(Estimate estimate, EstimateSection section)
            => true;

        public Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
        {
            if (Refusal is not null)
            {
                return Task.FromResult<string>(null);
            }

            Calls++;
            Amount = section.IncludedLines.Sum(line => OrderEstimateConversionTarget.AcceptedAmount(estimate, line));

            return Task.FromResult($"{Name}:order-id");
        }

        public string ExplainRefusal(Estimate estimate, EstimateSection section)
            => Refusal;
    }
}
