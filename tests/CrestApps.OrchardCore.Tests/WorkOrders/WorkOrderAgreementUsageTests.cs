using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Core.Indexes;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// A work order counts against its agreement under one id, so completing it again is the same usage at another time.
/// </summary>
public sealed class WorkOrderAgreementUsageTests
{
    [Fact]
    public async Task AWorkOrderCompletedAgain_IsTheSameUsage()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var completed = CalendarTestHarness.Now;
        await harness.RunAsync(services => services.GetRequiredService<WorkOrderStore>().CreateAsync(new WorkOrder
        {
            ItemId = "w1",
            Number = "WO-1",
            AccountId = "contoso",
            AgreementId = "gold",
            CompletedUtc = completed,
            Lines = [new WorkOrderLine { Kind = WorkOrderLineKind.Labor, Billable = true, QuantityUsed = 5 }],
        }, TestContext.Current.CancellationToken).AsTask());

        // Act
        var first = await ListAsync(harness, completed);
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<WorkOrderStore>();
            var workOrder = await store.FindByIdAsync("w1", TestContext.Current.CancellationToken);
            workOrder.CompletedUtc = completed.AddMonths(1);
            await store.UpdateAsync(workOrder, TestContext.Current.CancellationToken);
        });
        var again = await ListAsync(harness, completed.AddMonths(1));

        // Assert
        Assert.Equal(("w1", 300d), (Assert.Single(first).EntryId, first[0].Minutes));
        Assert.Equal((first[0].Source, first[0].EntryId), (Assert.Single(again).Source, again[0].EntryId));
        Assert.NotEqual(first[0].StartUtc, again[0].StartUtc);
    }

    // Billed itself, as time and materials or at a price agreed for the visit, its labor is paid for already.
    [Theory]
    [InlineData(null, null, 1)]
    [InlineData("t1", null, 0)]
    [InlineData(null, "i1", 0)]
    public async Task AWorkOrderOnAnInvoice_DoesntUseTheHours(string transactionId, string invoiceId, int expected)
    {
        // Arrange
        await using var harness = await CreateAsync();
        await harness.RunAsync(services => services.GetRequiredService<WorkOrderStore>().CreateAsync(new WorkOrder
        {
            ItemId = "w1",
            Number = "WO-1",
            AccountId = "contoso",
            AgreementId = "gold",
            CompletedUtc = CalendarTestHarness.Now,
            InvoiceTransactionId = transactionId,
            InvoiceId = invoiceId,
            Lines = [new WorkOrderLine { Kind = WorkOrderLineKind.Labor, Billable = true, QuantityUsed = 5 }],
        }, TestContext.Current.CancellationToken).AsTask());

        // Act
        var usage = await ListAsync(harness, CalendarTestHarness.Now);

        // Assert
        Assert.Equal(expected, usage.Count);
    }

    private static Task<CalendarTestHarness> CreateAsync()
    {
        var versions = new Mock<IAgreementVersionService>();
        versions.Setup(service => service.ListIdsAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>())).ReturnsAsync(["gold"]);

        return CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddScoped<WorkOrderStore>();
                services.AddSingleton(versions.Object);
            },
            WorkOrdersIndexSchema.CreateAsync,
            [new WorkOrderIndexProvider()],
            [WorkOrdersConstants.CollectionName]);
    }

    private static Task<IReadOnlyList<AgreementUsage>> ListAsync(CalendarTestHarness harness, DateTime day)
        => harness.RunAsync(
            services => ActivatorUtilities.CreateInstance<WorkOrderAgreementUsageProvider>(services)
                .ListAsync(new Agreement { ItemId = "gold", AccountId = "contoso" }, day.AddDays(-1), day.AddDays(1), TestContext.Current.CancellationToken),
            commit: false);
}
