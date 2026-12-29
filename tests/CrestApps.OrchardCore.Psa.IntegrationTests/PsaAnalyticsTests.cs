using System.Security.Claims;
using CrestApps.OrchardCore.Psa.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.Psa.Analytics.Reports;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// PSA Analytics on a tenant set up from the Psa recipe: the KPI reports run on the blocks' data sets, and the nightly
/// snapshot is kept and published, its money only to a person who may see it.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class PsaAnalyticsTests
{
    private readonly PsaTestHost _host;

    public PsaAnalyticsTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task KpiReports_RunForTheAdministrator()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act and assert
        await _host.InTenantAsync(tenant, async services =>
        {
            var admin = await AdminAsync(services);
            var reports = services.GetRequiredService<IReportManager>();

            foreach (var name in new[] { "psa-kpis", "psa-financial-kpis" })
            {
                var document = await reports.GetReport(name).RunAsync(new ReportContext(new ReportFilter { ReportName = name }) { User = admin }, cancellationToken);

                Assert.NotEmpty(document.Sections);
                Assert.Contains(document.Sections, section => section.Metrics?.Count > 0);

                // A KPI with nothing to measure on the new tenant has no value, so its card says "No data", and no
                // line about a value it doesn't have, such as "90% within -.".
                var metrics = document.Sections.SelectMany(section => section.Metrics ?? []).ToList();
                Assert.All(metrics, metric => Assert.NotEqual("-", metric.Value));
                Assert.All(metrics.Where(metric => metric.Value is null), metric => Assert.Null(metric.Hint));
                Assert.All(metrics, metric => Assert.DoesNotContain(" -", metric.Hint ?? string.Empty, StringComparison.Ordinal));
            }
        });
    }

    [Fact]
    public async Task NightlySnapshot_IsKeptOncePerDay_AndItsMoneyNeedsTheFinancialPermission()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act: the task runs twice in a night; the second run keeps the first snapshot.
        for (var run = 0; run < 2; run++)
        {
            await _host.InTenantAsync(tenant, services => new PsaKpiSnapshotBackgroundTask().DoWorkAsync(services, cancellationToken));
        }

        // Assert
        await _host.InTenantAsync(tenant, async services =>
        {
            var admin = await AdminAsync(services);
            var source = services.GetRequiredService<IDataSourceManager>().GetDataSource(PsaAnalyticsReportDataSource.Name);
            var rows = await source.ReadRowsAsync(new DataSourceQuery
            {
                DataSet = PsaKpiSnapshotsDataSet.DataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                Context = new DataSourceContext { User = admin },
            }, 100, cancellationToken);

            Assert.Single(rows.Rows);

            var adminSets = (await source.GetDataSetsAsync(new DataSourceContext { User = admin }, cancellationToken)).Select(set => set.Name).ToList();
            var nobodySets = (await source.GetDataSetsAsync(new DataSourceContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }, cancellationToken)).Select(set => set.Name).ToList();

            Assert.Contains(PsaFinancialKpiSnapshotsDataSet.DataSetName, adminSets);
            Assert.DoesNotContain(PsaFinancialKpiSnapshotsDataSet.DataSetName, nobodySets);
            Assert.DoesNotContain(PsaKpiSnapshotsDataSet.DataSetName, nobodySets);
        });
    }

    private static async Task<ClaimsPrincipal> AdminAsync(IServiceProvider services)
    {
        var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);

        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
    }
}
