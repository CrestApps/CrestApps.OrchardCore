using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;
using YesSql.Services;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Stores records of employment in the Payroll collection.
/// </summary>
public sealed class RecordOfEmploymentStore : DocumentCatalog<RecordOfEmployment, PayrollRecordOfEmploymentIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public RecordOfEmploymentStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <summary>
    /// Lists the records matching a filter on the index.
    /// </summary>
    /// <param name="filter">The filter.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    public async Task<IReadOnlyList<RecordOfEmployment>> ListAsync(System.Linq.Expressions.Expression<Func<PayrollRecordOfEmploymentIndex, bool>> filter, CancellationToken cancellationToken = default)
        => (await Session.Query<RecordOfEmployment, PayrollRecordOfEmploymentIndex>(filter, collection: CollectionName).ListAsync(cancellationToken)).ToList();
}
