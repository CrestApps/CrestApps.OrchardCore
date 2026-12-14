using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Invoicing.Migrations;

/// <summary>
/// Creates the billing review index of the Billing feature (plan M17) and asks for the billable items kept before it to
/// be indexed, in the background.
/// </summary>
// PSA lane wp13: a new migration class of its own; Invoicing's existing migrations are unchanged.
public sealed class BillingReviewMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingReviewMigrations"/> class.
    /// </summary>
    /// <param name="steps">The resumable steps.</param>
    public BillingReviewMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    /// <summary>
    /// Creates the index tables and asks for the existing billable items to be indexed.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> CreateAsync()
    {
        await CreateTablesAsync(SchemaBuilder);
        await _steps.RequestAsync(BillableItemReviewIndexStep.StepName);

        return 1;
    }

    /// <summary>
    /// Creates the billing review index table, the posting rule index table, and their indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateTablesAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<BillableItemReviewIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(InvoiceIndexProvider.IdLength))
            .Column<string>("ReviewState", column => column.WithLength(InvoiceIndexProvider.ShortLength))
            .Column<string>("PartyKind", column => column.Nullable().WithLength(InvoiceIndexProvider.ShortLength))
            .Column<string>("PartyId", column => column.Nullable().WithLength(InvoiceIndexProvider.PartyIdLength))
            .Column<string>("PartyName", column => column.Nullable().WithLength(InvoiceIndexProvider.TextLength))
            .Column<string>("Currency", column => column.Nullable().WithLength(3))
            .Column<DateTime>("Date")
            .Column<string>("Kind", column => column.Nullable().WithLength(InvoiceIndexProvider.ShortLength))
            .Column<string>("SourceType", column => column.Nullable().WithLength(BillableItemReviewIndexProvider.KindLength))
            .Column<string>("AgreementId", column => column.Nullable().WithLength(InvoiceIndexProvider.PartyIdLength))
            .Column<string>("ProjectId", column => column.Nullable().WithLength(InvoiceIndexProvider.PartyIdLength))
            .Column<string>("SubjectKind", column => column.Nullable().WithLength(BillableItemReviewIndexProvider.KindLength))
            .Column<string>("SubjectId", column => column.Nullable().WithLength(InvoiceIndexProvider.PartyIdLength))
            .Column<string>("InvoiceId", column => column.Nullable().WithLength(InvoiceIndexProvider.IdLength))
            .Column<bool>("IsBilled")
            .Column<decimal>("Amount", column => column.WithPrecision(18).WithScale(4))
            .Column<DateTime>("DeferredUntil", column => column.Nullable())
            .Column<DateTime>("CreatedUtc"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillableItemReviewIndex>(table => table
            .CreateIndex("IDX_BillableItemReviewIndex_ItemId", "ItemId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillableItemReviewIndex>(table => table
            .CreateIndex("IDX_BillableItemReviewIndex_State", "ReviewState", "Date", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillableItemReviewIndex>(table => table
            .CreateIndex("IDX_BillableItemReviewIndex_Party", "PartyKind", "PartyId", "ReviewState", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillableItemReviewIndex>(table => table
            .CreateIndex("IDX_BillableItemReviewIndex_Agreement", "AgreementId", "ReviewState", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillableItemReviewIndex>(table => table
            .CreateIndex("IDX_BillableItemReviewIndex_Project", "ProjectId", "ReviewState", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillableItemReviewIndex>(table => table
            .CreateIndex("IDX_BillableItemReviewIndex_Source", "SourceType", "ReviewState", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.CreateMapIndexTableAsync<BillingPostingRuleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(InvoiceIndexProvider.IdLength))
            .Column<string>("Name", column => column.Nullable().WithLength(InvoiceIndexProvider.TextLength))
            .Column<string>("SourceType", column => column.Nullable().WithLength(BillableItemReviewIndexProvider.KindLength))
            .Column<bool>("Enabled"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillingPostingRuleIndex>(table => table
            .CreateIndex("IDX_BillingPostingRuleIndex_ItemId", "ItemId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<BillingPostingRuleIndex>(table => table
            .CreateIndex("IDX_BillingPostingRuleIndex_Enabled", "Enabled", "Name", "DocumentId"),
            collection: InvoicingConstants.CollectionName);
    }
}
