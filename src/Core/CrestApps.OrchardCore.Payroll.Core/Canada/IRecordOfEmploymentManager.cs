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
/// Manages records of employment.
/// </summary>
public interface IRecordOfEmploymentManager : ICatalogManager<RecordOfEmployment>
{
    /// <summary>
    /// Lists the records of some employers, or of all when <paramref name="employerIds"/> is <see langword="null"/>, the
    /// latest first.
    /// </summary>
    /// <param name="employerIds">The employers, or <see langword="null"/> for every one.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<RecordOfEmployment>> ListByEmployersAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fills a new draft for a person: the first day worked (the hire date, or the day after the last issued record), the
    /// last day paid, the occupation, the pay frequency and everything their final statements give.
    /// </summary>
    /// <param name="record">The draft, with its pay profile.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SuggestAsync(RecordOfEmployment record, CancellationToken cancellationToken = default);

    /// <summary>
    /// Works out a draft's pay periods, amounts and notes again from the final statements, for its days.
    /// </summary>
    /// <param name="record">The draft.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task FillAsync(RecordOfEmployment record, CancellationToken cancellationToken = default);
}
