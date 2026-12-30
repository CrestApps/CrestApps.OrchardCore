using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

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
