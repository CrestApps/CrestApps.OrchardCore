using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Finds the reviews of past pay by employer.
/// </summary>
public sealed class PayrollPayTaxReviewIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the employer.
    /// </summary>
    public string EmployerId { get; set; }

    /// <summary>
    /// Gets or sets whether something is left to decide.
    /// </summary>
    public bool IsOpen { get; set; }
}

/// <summary>
/// Maps reviews to <see cref="PayrollPayTaxReviewIndex"/>.
/// </summary>
public sealed class PayTaxReviewIndexProvider : IndexProvider<PayTaxReview>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayTaxReviewIndexProvider"/> class.
    /// </summary>
    public PayTaxReviewIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<PayTaxReview> context)
        => context
            .For<PayrollPayTaxReviewIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(review => new PayrollPayTaxReviewIndex
            {
                ItemId = review.ItemId,
                EmployerId = review.EmployerId,
                IsOpen = review.ClosedUtc is null,
            });
}

/// <summary>
/// The table of <see cref="PayrollPayTaxReviewIndex"/>.
/// </summary>
public static class PayTaxReviewIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollPayTaxReviewIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("EmployerId", column => column.Nullable().WithLength(26))
            .Column<bool>("IsOpen"),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollPayTaxReviewIndex>(table => table
            .CreateIndex("IDX_PayrollPayTaxReviewIndex_Employer", "EmployerId", "IsOpen"),
            collection: PayrollConstants.CollectionName);
    }
}
