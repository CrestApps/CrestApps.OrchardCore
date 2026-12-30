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
/// Maps records of employment to <see cref="PayrollRecordOfEmploymentIndex"/> rows.
/// </summary>
public sealed class RecordOfEmploymentIndexProvider : IndexProvider<RecordOfEmployment>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentIndexProvider"/> class.
    /// </summary>
    public RecordOfEmploymentIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<RecordOfEmployment> context)
        => context
            .For<PayrollRecordOfEmploymentIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(record => new PayrollRecordOfEmploymentIndex
            {
                ItemId = record.ItemId,
                EmployerId = record.EmployerId,
                ProfileId = record.ProfileId,
                Status = record.Status.ToString(),
            });
}
