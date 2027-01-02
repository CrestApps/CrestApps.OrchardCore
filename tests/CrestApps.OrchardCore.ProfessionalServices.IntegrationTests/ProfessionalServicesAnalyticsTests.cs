using System.Security.Claims;
using CrestApps.OrchardCore.ProfessionalServices.Analytics;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Professional Services Analytics on a tenant set up from the Professional Services recipe: the KPI reports run on the blocks' data sets, and the nightly
/// snapshot is kept and published, its money only to a person who may see it, and the trends drawn from the snapshots only
/// to a person who may see the whole site's figures.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProfessionalServicesAnalyticsTests
{
    private readonly ProfessionalServicesTestHost _host;

    public ProfessionalServicesAnalyticsTests(ProfessionalServicesTestHost host)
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

            foreach (var name in new[] { "professional-services-kpis", "professional-services-financial-kpis" })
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
            await _host.InTenantAsync(tenant, services => new ProfessionalServicesKpiSnapshotBackgroundTask().DoWorkAsync(services, cancellationToken));
        }

        // Assert
        await _host.InTenantAsync(tenant, async services =>
        {
            var admin = await AdminAsync(services);
            var source = services.GetRequiredService<IDataSourceManager>().GetDataSource(ProfessionalServicesAnalyticsReportDataSource.Name);
            var rows = await source.ReadRowsAsync(new DataSourceQuery
            {
                DataSet = ProfessionalServicesKpiSnapshotsDataSet.DataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                Context = new DataSourceContext { User = admin },
            }, 100, cancellationToken);

            Assert.Single(rows.Rows);

            var adminSets = (await source.GetDataSetsAsync(new DataSourceContext { User = admin }, cancellationToken)).Select(set => set.Name).ToList();
            var nobodySets = (await source.GetDataSetsAsync(new DataSourceContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }, cancellationToken)).Select(set => set.Name).ToList();

            Assert.Contains(ProfessionalServicesFinancialKpiSnapshotsDataSet.DataSetName, adminSets);
            Assert.DoesNotContain(ProfessionalServicesFinancialKpiSnapshotsDataSet.DataSetName, nobodySets);
            Assert.DoesNotContain(ProfessionalServicesKpiSnapshotsDataSet.DataSetName, nobodySets);
        });
    }

    [Fact]
    public async Task Trend_CountsTheWholeSite_SoOnlyAPersonWhoMaySeeItGetsIt()
    {
        // Arrange: two nights of snapshots.
        var tenant = await _host.CreateTenantAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        await _host.InTenantAsync(tenant, async services =>
        {
            var snapshots = services.GetRequiredService<ProfessionalServicesKpiSnapshotService>();
            var today = await services.GetRequiredService<ProfessionalServicesKpiService>().GetTodayAsync();

            await snapshots.TakeAsync(today.AddDays(-2), cancellationToken);
            await snapshots.TakeAsync(today.AddDays(-1), cancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
        });

        // Act
        async Task<IReadOnlyList<bool>> HasTrendAsync(params Permission[] permissions)
            => await _host.InTenantAsync(tenant, async services =>
            {
                var user = new ClaimsPrincipal(new ClaimsIdentity(permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name)), "Test"));
                var reports = services.GetRequiredService<IReportManager>();
                var found = new List<bool>();

                foreach (var name in new[] { "professional-services-kpis", "professional-services-financial-kpis" })
                {
                    var document = await reports.GetReport(name).RunAsync(new ReportContext(new ReportFilter { ReportName = name }) { User = user }, cancellationToken);

                    found.Add(document.Sections.Any(section => section.Title == "Trend"));
                }

                return (IReadOnlyList<bool>)found;
            });

        var narrow = await HasTrendAsync(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials);
        var wide = await HasTrendAsync(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials, ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends);

        // Assert
        Assert.Equal([false, false], narrow);
        Assert.Equal([true, true], wide);
    }

    private static async Task<ClaimsPrincipal> AdminAsync(IServiceProvider services)
    {
        var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);

        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
    }
}
