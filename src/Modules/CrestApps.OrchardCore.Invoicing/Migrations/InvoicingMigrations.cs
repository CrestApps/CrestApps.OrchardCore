using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Invoicing.Migrations;

/// <summary>
/// Creates the index tables of invoices and credit notes in the <c>Invoicing</c> collection.
/// </summary>
internal sealed class InvoicingMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoicingMigrations"/> class.
    /// </summary>
    /// <param name="steps">The steps that go on in the background.</param>
    public InvoicingMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<InvoiceIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(InvoiceIndexProvider.IdLength))
            .Column<string>("Number", column => column.Nullable().WithLength(InvoiceIndexProvider.ShortLength))
            .Column<int>("Status")
            .Column<int>("Settlement")
            .Column<string>("BillToKind", column => column.Nullable().WithLength(InvoiceIndexProvider.ShortLength))
            .Column<string>("BillToId", column => column.Nullable().WithLength(InvoiceIndexProvider.PartyIdLength))
            .Column<string>("BillToName", column => column.Nullable().WithLength(InvoiceIndexProvider.TextLength))
            .Column<string>("BillToEmail", column => column.Nullable().WithLength(InvoiceIndexProvider.TextLength))
            .Column<string>("Reference", column => column.Nullable().WithLength(InvoiceIndexProvider.TextLength))
            .Column<string>("Currency", column => column.Nullable().WithLength(3))
            .Column<decimal>("Total")
            .Column<decimal>("AmountDue")
            .Column<DateTime>("DueDate", column => column.Nullable())
            .Column<DateTime>("IssuedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc")
            .Column<string>("TransactionId", column => column.Nullable().WithLength(InvoiceIndexProvider.IdLength))
            .Column<string>("SourceType", column => column.Nullable().WithLength(InvoiceIndexProvider.ShortLength))
            .Column<string>("SourceId", column => column.Nullable().WithLength(InvoiceIndexProvider.PartyIdLength)),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_ItemId", "ItemId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_Number", "Number", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_Status", "Status", "Settlement", "DueDate", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_BillTo", "BillToKind", "BillToId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_Transaction", "TransactionId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await CreateBillToEmailIndexAsync();

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_Source", "SourceType", "SourceId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_Created", "CreatedUtc", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<CreditNoteIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(InvoiceIndexProvider.IdLength))
            .Column<string>("Number", column => column.Nullable().WithLength(InvoiceIndexProvider.ShortLength))
            .Column<string>("InvoiceId", column => column.Nullable().WithLength(InvoiceIndexProvider.IdLength))
            .Column<int>("Status")
            .Column<string>("Currency", column => column.Nullable().WithLength(3))
            .Column<decimal>("Total")
            .Column<DateTime>("IssuedUtc", column => column.Nullable()),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<CreditNoteIndex>(table => table
            .CreateIndex("IDX_CreditNoteIndex_ItemId", "ItemId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<CreditNoteIndex>(table => table
            .CreateIndex("IDX_CreditNoteIndex_Invoice", "InvoiceId", "Status", "DocumentId"),
            collection: InvoicingConstants.CollectionName);

        await CreateRelatedInvoiceColumnAsync();

        return 4;
    }

    /// <summary>
    /// Adds the bill-to's e-mail to the invoice index, so a person's invoices can be found by it for a privacy request.
    /// Invoices saved before keep it empty until they are saved again.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .AddColumn<string>("BillToEmail", column => column.Nullable().WithLength(InvoiceIndexProvider.TextLength)),
            collection: InvoicingConstants.CollectionName);

        await CreateBillToEmailIndexAsync();

        return 2;
    }

    /// <summary>
    /// Adds the invoice a debit note relates to, so an invoice's late fees are found by it. No debit note was made before.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await CreateRelatedInvoiceColumnAsync();

        return 3;
    }

    /// <summary>
    /// The due date of the invoice index became the day of the oldest part still owed. The open invoices with a payment
    /// schedule are indexed again in the background, some a minute until none is left, by the
    /// <see cref="InvoicePartDueDatesStep"/>.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom3Async()
    {
        await _steps.RequestAsync(InvoicePartDueDatesStep.StepName);

        return 4;
    }

    private async Task CreateRelatedInvoiceColumnAsync()
    {
        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .AddColumn<string>("RelatedInvoiceId", column => column.Nullable().WithLength(InvoiceIndexProvider.IdLength)),
            collection: InvoicingConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_Related", "RelatedInvoiceId", "DocumentId"),
            collection: InvoicingConstants.CollectionName);
    }

    private Task CreateBillToEmailIndexAsync()
        => SchemaBuilder.AlterIndexTableAsync<InvoiceIndex>(table => table
            .CreateIndex("IDX_InvoiceIndex_BillToEmail", "BillToEmail", "DocumentId"),
            collection: InvoicingConstants.CollectionName);
}
