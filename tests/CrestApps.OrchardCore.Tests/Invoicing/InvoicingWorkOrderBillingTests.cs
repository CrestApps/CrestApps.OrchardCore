using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// With Invoicing on, a completed work order is billed as an issued invoice with its labor and parts, billed to whoever
/// owes it, once.
/// </summary>
public sealed class InvoicingWorkOrderBillingTests
{
    [Fact]
    public async Task AWorkOrder_IsBilledAsAnIssuedInvoiceWithItsLines_Once()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var request = new WorkOrderBillingRequest
        {
            WorkOrder = new WorkOrder
            {
                ItemId = "work-order-1",
                Number = "WO-1001",
                Summary = "Boiler repair",
                AccountId = "account-1",
                Contact = new WorkOrderContact { Name = "Pat Doe", Email = "pat@fabrikam.example" },
            },
            Amount = 190m,
            Currency = "USD",
            Payer = new PartyRef(PartyKinds.Account, "account-1"),
            TaxCategoryCode = "services",
            Lines =
            [
                new WorkOrderBillingLine { Kind = WorkOrderLineKind.Service, Description = "Labor", Quantity = 2m, UnitPrice = 80m },
                new WorkOrderBillingLine { Kind = WorkOrderLineKind.Product, Description = "Filter", Quantity = 3m, UnitPrice = 10m, ProductId = "product-1", TaxCategoryCode = "goods" },
            ],
        };

        // Act
        var first = await BillAsync(harness, request);
        var again = await BillAsync(harness, request);

        // Assert
        Assert.False(string.IsNullOrEmpty(first.TransactionId));
        Assert.Equal((first.InvoiceId, first.TransactionId), (again.InvoiceId, again.TransactionId));
        Assert.Equal("INV-1001", first.InvoiceNumber);

        var invoice = await harness.FindInvoiceAsync(first.InvoiceId);
        Assert.Equal((InvoiceStatus.Open, WorkOrdersConstants.ReferenceType, "work-order-1", "WO-1001"), (invoice.Status, invoice.SourceType, invoice.SourceId, invoice.Reference));
        Assert.Equal(new PartyRef(PartyKinds.Account, "account-1"), invoice.BillTo.Party);
        Assert.Equal("pat@fabrikam.example", invoice.BillTo.Contact.Email);
        Assert.Collection(
            invoice.Lines,
            line => Assert.Equal((DocumentLineKind.Service, "Labor", 160m, "services"), (line.Kind, line.Name, line.Net, line.TaxCategoryCode)),
            line => Assert.Equal((DocumentLineKind.Item, "Filter", 30m, "goods", "product-1"), (line.Kind, line.Name, line.Net, line.TaxCategoryCode, line.ProductId)));
        Assert.Equal(190m, invoice.Totals.Total);

        var transaction = await harness.FindTransactionAsync(first.TransactionId);
        Assert.Equal(190m, transaction.TotalAmount);
    }

    // With nobody to bill the invoice can't be issued: its draft stays, and so does what the caller does next.
    [Fact]
    public async Task AnInvoiceThatCantBeIssued_IsKeptAsADraft_AndCancelsNothingOfTheCaller()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var request = new WorkOrderBillingRequest
        {
            WorkOrder = new WorkOrder { ItemId = "work-order-2", Number = "WO-1002", Summary = "Boiler repair" },
            Amount = 80m,
            Currency = "USD",
            Lines = [new WorkOrderBillingLine { Kind = WorkOrderLineKind.Service, Description = "Labor", Quantity = 1m, UnitPrice = 80m }],
        };

        // Act
        var (billed, callers) = await harness.InScopeAsync(async services =>
        {
            var result = await CreateBilling(services).InvoiceAsync(request, TestContext.Current.CancellationToken);
            var manager = services.GetRequiredService<IInvoiceManager>();
            var next = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            next.Currency = "USD";
            await manager.CreateAsync(next, TestContext.Current.CancellationToken);

            return (result, next.ItemId);
        });

        // Assert
        Assert.True(string.IsNullOrEmpty(billed.TransactionId));
        Assert.Equal(InvoiceStatus.Draft, (await harness.FindInvoiceAsync(billed.InvoiceId)).Status);
        Assert.NotNull(await harness.FindInvoiceAsync(callers));
    }

    // The issue command saves the invoice and then tells the observers; what they write, such as a webhook to send, is
    // kept too.
    [Fact]
    public async Task WhatAnObserverWritesWhenTheInvoiceIsIssued_IsKept()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInvoiceObserver, IssueNoteObserver>());
        var request = new WorkOrderBillingRequest
        {
            WorkOrder = new WorkOrder { ItemId = "work-order-3", Number = "WO-1003", Summary = "Boiler repair" },
            Amount = 80m,
            Currency = "USD",
            Payer = new PartyRef(PartyKinds.Account, "account-1"),
            Lines = [new WorkOrderBillingLine { Kind = WorkOrderLineKind.Service, Description = "Labor", Quantity = 1m, UnitPrice = 80m }],
        };

        // Act
        var billed = await BillAsync(harness, request);

        // Assert
        var notes = await harness.InScopeAsync(async services => (await services.GetRequiredService<ISession>().Query().For<IssueNote>().ListAsync()).ToList());
        Assert.Equal([billed.InvoiceId], notes.Select(note => note.InvoiceId));
    }

    private sealed class IssueNote
    {
        public string InvoiceId { get; set; }
    }

    private sealed class IssueNoteObserver(ISession session) : IInvoiceObserver
    {
        public Task IssuedAsync(Invoice invoice, CancellationToken cancellationToken = default)
            => session.SaveAsync(new IssueNote { InvoiceId = invoice.ItemId }, cancellationToken: cancellationToken);
    }

    [Fact]
    public void InvoicingBilling_WinsOverThePlainDebt()
        => Assert.True(new InvoicingWorkOrderBilling(null, null, null, NullLogger<InvoicingWorkOrderBilling>.Instance).Priority > 0);

    private static Task<WorkOrderBillingResult> BillAsync(InvoicingTestHarness harness, WorkOrderBillingRequest request)
        => harness.InScopeAsync(services => CreateBilling(services).InvoiceAsync(request, TestContext.Current.CancellationToken));

    private static InvoicingWorkOrderBilling CreateBilling(IServiceProvider services)
        => new(
            services.GetRequiredService<IInvoiceManager>(),
            services.GetRequiredService<ISession>(),
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<InvoicingWorkOrderBilling>.Instance);
}
