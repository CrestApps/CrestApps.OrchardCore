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
/// Registers records of employment.
/// </summary>
public static class RecordOfEmploymentServiceCollectionExtensions
{
    /// <summary>
    /// Adds the store, the manager and what works a record out. The feature that carries the recipe step registers
    /// <see cref="RecordOfEmploymentHandler"/>, so the rules come with the step.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRecordsOfEmploymentCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<RecordOfEmploymentStore>();
        services.TryAddScoped<RecordsOfEmployment>();
        services.TryAddScoped<IRecordOfEmploymentManager, RecordOfEmploymentManager>();
        services.TryAddScoped<ICatalogManager<RecordOfEmployment>>(serviceProvider => serviceProvider.GetRequiredService<IRecordOfEmploymentManager>());

        return services;
    }
}
