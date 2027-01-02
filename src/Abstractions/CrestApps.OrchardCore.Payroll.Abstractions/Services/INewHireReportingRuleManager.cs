using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the days to report a new hire.
/// </summary>
public interface INewHireReportingRuleManager : ICatalogManager<NewHireReportingRule>
{
    /// <summary>
    /// Lists every record.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<NewHireReportingRule>> ListAsync(CancellationToken cancellationToken = default);
}
