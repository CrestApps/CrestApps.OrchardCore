using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Resources.Reports;

/// <summary>
/// A data set of the Record links data source.
/// </summary>
public interface IRecordLinksReportDataSet : IRecordDataSet
{
}
