using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the reviews of past pay.
/// </summary>
public sealed class PayTaxReviewStore : DocumentCatalog<PayTaxReview, PayrollPayTaxReviewIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayTaxReviewStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public PayTaxReviewStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <summary>
    /// Lists the reviews of employers.
    /// </summary>
    /// <param name="employerIds">The employers.</param>
    /// <param name="openOnly">Whether only the open ones.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The reviews, newest first.</returns>
    public async Task<IReadOnlyList<PayTaxReview>> ListAsync(IReadOnlyCollection<string> employerIds, bool openOnly, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employerIds);

        if (employerIds.Count == 0)
        {
            return [];
        }

        var ids = employerIds.ToArray();
        var query = Session.Query<PayTaxReview, PayrollPayTaxReviewIndex>(index => index.EmployerId.IsIn(ids), collection: CollectionName);

        if (openOnly)
        {
            query = query.Where(index => index.IsOpen);
        }

        return [.. (await query.ListAsync(cancellationToken)).OrderByDescending(review => review.CreatedUtc)];
    }
}
