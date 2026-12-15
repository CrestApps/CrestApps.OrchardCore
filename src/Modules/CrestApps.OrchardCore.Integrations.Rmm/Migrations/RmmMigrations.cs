using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Migrations;

/// <summary>
/// Creates the tables of the RMM integration.
/// </summary>
internal sealed class RmmMigrations : DataMigration
{
    /// <summary>
    /// Creates the connection, account mapping, alert and device tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await RmmIndexing.CreateAsync(SchemaBuilder);

        return 2;
    }

    /// <summary>
    /// Indexes the alerts' titles and devices' names, which the alert list searches, and indexes the alerts kept so far
    /// again once the site has started.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await RmmIndexing.AddAlertSearchColumnsAsync(SchemaBuilder);

        ShellScope.AddDeferredTask(scope => ReindexAlertsAsync(scope.ServiceProvider));

        return 2;
    }

    private static async Task ReindexAlertsAsync(IServiceProvider serviceProvider)
    {
        const int batchSize = 200;

        var session = serviceProvider.GetRequiredService<ISession>();

        for (var skip = 0; ; skip += batchSize)
        {
            var alerts = (await session.Query<RmmAlert, RmmAlertIndex>(collection: RmmConstants.CollectionName)
                .OrderBy(index => index.Id)
                .Skip(skip)
                .Take(batchSize)
                .ListAsync()).ToList();

            foreach (var alert in alerts)
            {
                await session.SaveAsync(alert, collection: RmmConstants.CollectionName);
            }

            await session.SaveChangesAsync();

            if (alerts.Count < batchSize)
            {
                return;
            }
        }
    }
}
