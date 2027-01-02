using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Orders.Migrations;

/// <summary>
/// Creates the index table that finds orders.
/// </summary>
internal sealed class OrderMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public OrderMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<OrderIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("OrderNumber", column => column.WithLength(20))
            .Column<string>("UserId", column => column.WithLength(26))
            .Column<string>("CustomerId", column => column.WithLength(26))
            .Column<string>("CustomerEmail", column => column.WithLength(255))
            .Column<string>("CartId", column => column.WithLength(26))
            .Column<string>("CheckoutSessionId", column => column.WithLength(26))
            .Column<int>("Status")
            .Column<DateTime>("CreatedUtc")
            .Column<DateTime>("PaidUtc", column => column.Nullable())
            .Column<DateTime>("BudgetCommittedUtc", column => column.Nullable())
            .Column<DateTime>("AnonymizedUtc", column => column.Nullable())
            .Column<string>("Channel", column => column.Nullable().WithLength(16))
            .Column<string>("LocationId", column => column.Nullable().WithLength(26))
            .Column<string>("ShiftId", column => column.Nullable().WithLength(26))
            .Column<string>("AccountId", column => column.Nullable().WithLength(26))
            .Column<string>("PurchaseOrderNumber", column => column.Nullable().WithLength(64)),
            collection: OrderConstants.CollectionName
        );

        await SchemaBuilder.AlterIndexTableAsync<OrderIndex>(table =>
        {
            table.CreateIndex("IDX_OrderIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_OrderIndex_OrderNumber", "OrderNumber");
            table.CreateIndex("IDX_OrderIndex_UserId", "UserId");
            table.CreateIndex("IDX_OrderIndex_CustomerId", "CustomerId");
            table.CreateIndex("IDX_OrderIndex_CustomerEmail", "CustomerEmail");
            table.CreateIndex("IDX_OrderIndex_CartId", "CartId");
            table.CreateIndex("IDX_OrderIndex_Status_CreatedUtc", "Status", "CreatedUtc");
            table.CreateIndex("IDX_OrderIndex_ShiftId", "ShiftId");
            table.CreateIndex("IDX_OrderIndex_Channel", "Channel", "LocationId");
            table.CreateIndex("IDX_OrderIndex_AccountId", "AccountId");
            table.CreateIndex("IDX_OrderIndex_PurchaseOrder", "PurchaseOrderNumber");
        }, collection: OrderConstants.CollectionName);

        await CreateReportIndexAsync();
        await CreateSearchIndexAsync();

        return 8;
    }

    /// <summary>
    /// Adds the index reports read orders through, newest first by <c>CreatedUtc</c> a page at a time, so each page and
    /// each date range is found by seeking.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await CreateReportIndexAsync();

        return 2;
    }

    /// <summary>
    /// Adds the order index's account column. The Companies module that filled the company column is gone; a business
    /// order is placed for an account now, and nothing reads the company column any more. It is left in place and
    /// dropped in a later release, as the migrations' expand-then-contract rule requires.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await SchemaBuilder.AlterIndexTableAsync<OrderIndex>(table =>
        {
            table.AddColumn<string>("AccountId", column => column.Nullable().WithLength(26));
            table.CreateIndex("IDX_OrderIndex_AccountId", "AccountId");
        }, collection: OrderConstants.CollectionName);

        return 3;
    }

    /// <summary>
    /// Moves the notes stored on orders to their timelines, which this feature depends on. The move runs in the background,
    /// a few batches a minute until none is left, after the Timeline tables created in the same activation have committed.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom3Async()
    {
        await _steps.RequestAsync(OrderNotesStep.StepName);

        return 4;
    }

    /// <summary>
    /// Adds when an order was paid to the order index, so a business account's monthly budget counts a paid order in the
    /// month it was paid. An order indexed before this step has no paid time until it is saved again, and counts by when it
    /// was placed meanwhile, as every order did before; nothing is backfilled, so the step doesn't read every order.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom4Async()
    {
        await SchemaBuilder.AlterIndexTableAsync<OrderIndex>(table => table
            .AddColumn<DateTime>("PaidUtc", column => column.Nullable()),
            collection: OrderConstants.CollectionName);

        return 5;
    }

    /// <summary>
    /// Adds when an order last committed part of its account's budget to the order index, so a business account's monthly
    /// budget reads only the unpaid orders asked for or held this month rather than every unpaid order. The unpaid orders
    /// saved before this step are indexed again in the background, by the <see cref="UnpaidOrderBudgetsStep"/> that
    /// <see cref="UnpaidOrderBudgetsMigrations"/> asks for.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom5Async()
    {
        await SchemaBuilder.AlterIndexTableAsync<OrderIndex>(table => table
            .AddColumn<DateTime>("BudgetCommittedUtc", column => column.Nullable()),
            collection: OrderConstants.CollectionName);

        return 6;
    }

    /// <summary>
    /// Gives the orders stored without a currency theirs. The step runs in the background, some pages of orders a minute until
    /// none is left.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom6Async()
    {
        await _steps.RequestAsync(OrderCurrencyStep.StepName);

        return 7;
    }

    /// <summary>
    /// Adds the index orders are found through by their customer's name and by what is on them. The orders saved before this
    /// step are indexed again in the background, some a minute until none is left, by the <see cref="OrderSearchStep"/>.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom7Async()
    {
        await CreateSearchIndexAsync();
        await _steps.RequestAsync(OrderSearchStep.StepName);

        return 8;
    }

    private async Task CreateSearchIndexAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<OrderSearchIndex>(table => table
            .Column<string>("OrderId", column => column.WithLength(26))
            .Column<string>("Text", column => column.WithLength(OrderSearchIndex.MaxTextLength)),
            collection: OrderConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<OrderSearchIndex>(table => table
            .CreateIndex("IDX_OrderSearchIndex_OrderId", "OrderId"),
            collection: OrderConstants.CollectionName);
    }

    private Task<bool> CreateReportIndexAsync()
    {
        return IndexTableIndexCreation.CreateIfMissingAsync<OrderIndex>(
            SchemaBuilder,
            "IDX_OrderIndex_Report",
            OrderConstants.CollectionName,
            "CreatedUtc", "Id");
    }
}
