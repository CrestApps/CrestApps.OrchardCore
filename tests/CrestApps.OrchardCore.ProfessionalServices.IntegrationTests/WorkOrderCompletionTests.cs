using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Core.Indexes;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Completing a billable work order on a ProfessionalServices tenant. Invoicing's billing issues the invoice, and
/// issuing commits the session, which forgets the work order completion had read: the end-to-end run found the work
/// order saved again as a second document with the same id, one copy completed and one still in progress.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class WorkOrderCompletionTests
{
    private readonly ProfessionalServicesTestHost _host;

    public WorkOrderCompletionTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task CompleteAsync_BilledThroughInvoicing_KeepsOneWorkOrder()
    {
        // Arrange: a fixed-price work order of an account, in progress.
        var tenant = await _host.CreateTenantAsync(WorkOrdersConstants.Features.WorkOrders);
        var cancellationToken = TestContext.Current.CancellationToken;

        var workOrderId = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "Completion Account";
            account.Alter<global::OrchardCore.Title.Models.TitlePart>("TitlePart", part => part.Title = account.DisplayText);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var types = services.GetRequiredService<ICatalogManager<WorkOrderType>>();
            var type = await types.NewAsync(cancellationToken: cancellationToken);

            type.Name = "Repair";
            type.BillingMode = WorkOrderBillingMode.FixedPrice;
            type.FixedPrice = 150m;
            await types.CreateAsync(type, cancellationToken);

            var workOrders = services.GetRequiredService<WorkOrderService>();
            var created = await workOrders.CreateAsync(new WorkOrder { TypeId = type.ItemId, AccountId = account.ContentItemId, Summary = "The boiler bangs" }, "tester", cancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var started = await workOrders.ChangeStatusAsync(created.WorkOrder.ItemId, WorkOrderStatus.InProgress, null, null, "tester", cancellationToken);

            Assert.True(started.Succeeded, string.Join(" ", started.Errors));

            return created.WorkOrder.ItemId;
        });

        // Act
        var completed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<WorkOrderService>().CompleteAsync(workOrderId, "tester", cancellationToken));

        // Assert: one work order, completed and carrying its issued invoice of 150.
        Assert.True(completed.Succeeded, string.Join(" ", completed.Errors));

        var (copies, invoice) = await _host.InTenantAsync(tenant, async services =>
        {
            var documents = await services.GetRequiredService<ISession>()
                .Query<WorkOrder, WorkOrderIndex>(index => index.ItemId == workOrderId, collection: WorkOrdersConstants.CollectionName)
                .ListAsync(cancellationToken);
            var list = documents.ToList();
            var invoiceId = list.Select(copy => copy.InvoiceId).FirstOrDefault(id => !string.IsNullOrEmpty(id));

            return (list, invoiceId is null ? null : await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(invoiceId, cancellationToken));
        });

        var workOrder = Assert.Single(copies);

        Assert.Equal(WorkOrderStatus.Completed, workOrder.Status);
        Assert.NotNull(invoice);
        Assert.Equal(150m, invoice.Totals.Total);
        Assert.False(string.IsNullOrEmpty(workOrder.InvoiceTransactionId));
    }
}
