using YesSql.Sql;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Creates the index tables of Expenses.
/// </summary>
public static class ExpensesIndexSchema
{
    /// <summary>
    /// Creates the report, item, category, policy and mileage rate tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = ExpensesConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<ExpenseReportIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(ExpenseIndexing.IdLength))
            .Column<string>("Number", column => column.Nullable().WithLength(ExpenseIndexing.ShortLength))
            .Column<string>("UserId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("UserName", column => column.Nullable().WithLength(ExpenseIndexing.TextLength))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("Currency", column => column.Nullable().WithLength(3))
            .Column<decimal>("Total", column => column.WithPrecision(18).WithScale(4))
            .Column<bool>("HasPolicyExceptions")
            .Column<DateTime>("SubmittedUtc", column => column.Nullable())
            .Column<DateTime>("DecidedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ExpenseReportIndex>(table =>
        {
            table.CreateIndex("IDX_ExpenseReportIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ExpenseReportIndex_Number", "Number");
            table.CreateIndex("IDX_ExpenseReportIndex_User", "UserId", "Status", "CreatedUtc");
            table.CreateIndex("IDX_ExpenseReportIndex_Status", "Status", "CreatedUtc");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ExpenseItemIndex>(table => table
            .Column<string>("ReportId", column => column.WithLength(ExpenseIndexing.IdLength))
            .Column<string>("ItemId", column => column.Nullable().WithLength(ExpenseIndexing.IdLength))
            .Column<string>("UserId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("SubjectKind", column => column.Nullable().WithLength(ExpenseIndexing.ShortLength))
            .Column<string>("SubjectId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("AccountId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("AgreementId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("ProjectId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("CategoryId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<string>("PaymentMethod", column => column.Nullable().WithLength(20))
            .Column<bool>("Billable")
            .Column<bool>("Billed")
            .Column<decimal>("Amount", column => column.WithPrecision(18).WithScale(4))
            .Column<string>("Currency", column => column.Nullable().WithLength(3))
            .Column<decimal>("ConvertedAmount", column => column.WithPrecision(18).WithScale(4))
            .Column<string>("Merchant", column => column.Nullable().WithLength(ExpenseIndexing.TextLength))
            .Column<DateTime>("Date"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ExpenseItemIndex>(table =>
        {
            table.CreateIndex("IDX_ExpenseItemIndex_Report", "ReportId");
            table.CreateIndex("IDX_ExpenseItemIndex_UserDate", "UserId", "Date");
            table.CreateIndex("IDX_ExpenseItemIndex_Project", "ProjectId", "Status");
            table.CreateIndex("IDX_ExpenseItemIndex_Agreement", "AgreementId", "Status");
            table.CreateIndex("IDX_ExpenseItemIndex_Subject", "SubjectKind", "SubjectId");
            table.CreateIndex("IDX_ExpenseItemIndex_Billable", "Billable", "Billed", "Status");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ExpenseCategoryIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(ExpenseIndexing.IdLength))
            .Column<string>("Name", column => column.Nullable().WithLength(ExpenseIndexing.TextLength))
            .Column<bool>("Enabled"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ExpenseCategoryIndex>(table =>
        {
            table.CreateIndex("IDX_ExpenseCategoryIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ExpenseCategoryIndex_Name", "Name");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ExpensePolicyIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(ExpenseIndexing.IdLength))
            .Column<string>("Name", column => column.Nullable().WithLength(ExpenseIndexing.TextLength))
            .Column<string>("CategoryId", column => column.Nullable().WithLength(ExpenseIndexing.ForeignIdLength))
            .Column<bool>("Enabled"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ExpensePolicyIndex>(table =>
        {
            table.CreateIndex("IDX_ExpensePolicyIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ExpensePolicyIndex_Name", "Name");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<MileageRateIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(ExpenseIndexing.IdLength))
            .Column<string>("Name", column => column.Nullable().WithLength(ExpenseIndexing.TextLength))
            .Column<DateTime>("EffectiveFrom")
            .Column<string>("Currency", column => column.Nullable().WithLength(3)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<MileageRateIndex>(table =>
        {
            table.CreateIndex("IDX_MileageRateIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_MileageRateIndex_Effective", "EffectiveFrom");
        }, collection: collection);
    }
}
