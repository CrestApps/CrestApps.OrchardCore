using System.Net;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// Invoices on a site that has no estimates: nothing of theirs may need the Estimates feature.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class InvoicingWithoutEstimatesTests
{
    private readonly AgreementsTestHost _host;

    public InvoicingWithoutEstimatesTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task AnInvoiceOpens_AndPaidDepositsAreListed()
    {
        // Arrange: a deposit paid before the work, whose estimate nobody can look up here.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Area);
        var customer = new PartyRef(PartyKinds.User, "pat");
        var (depositId, invoiceId) = await _host.InTenantAsync(tenant, async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var deposit = await CreateAsync(invoices, customer, InvoiceKind.Prepayment);
            deposit.Status = InvoiceStatus.Open;
            deposit.IssuedUtc = DateTime.UtcNow;
            deposit.AmountPaid = 100m;
            deposit.SourceType = InvoicingConstants.EstimateReferenceType;
            deposit.SourceId = "gone";
            await invoices.CreateAsync(deposit, TestContext.Current.CancellationToken);

            var invoice = await CreateAsync(invoices, customer, InvoiceKind.Standard);
            await invoices.CreateAsync(invoice, TestContext.Current.CancellationToken);

            return (deposit.ItemId, invoice.ItemId);
        });
        using var admin = await _host.CreateAdminClientAsync(tenant);

        // Act
        using var page = await admin.GetAsync($"Admin/invoices/detail/{invoiceId}", TestContext.Current.CancellationToken);
        var available = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IInvoicePrepaymentService>().ListAvailableAsync(customer, "USD", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal(depositId, Assert.Single(available).ItemId);
    }

    private static async Task<Invoice> CreateAsync(IInvoiceManager invoices, PartyRef customer, InvoiceKind kind)
    {
        var invoice = await invoices.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        invoice.Kind = kind;
        invoice.Currency = "USD";
        invoice.BillTo = new DocumentParty { Party = customer, Contact = new() { Name = "Pat Doe" } };
        invoice.Lines = [new DocumentLine { Id = "work", Name = "Work", Quantity = 1m, UnitPrice = 100m, TaxTreatment = TaxTreatment.OutOfScope, TaxTreatmentReason = "Test" }];

        return invoice;
    }
}
