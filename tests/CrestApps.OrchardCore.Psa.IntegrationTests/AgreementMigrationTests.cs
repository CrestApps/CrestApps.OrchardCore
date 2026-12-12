using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The agreements' migration steps (WP06-T03 and T05; recipe R7, decision D-19) on a real tenant and database, against
/// the golden migration fixture: today's agreements are stored as the recipe step imports them, each step runs twice,
/// and the reports and the written records match the fixture.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AgreementMigrationTests
{
    private readonly PsaTestHost _host;

    public AgreementMigrationTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task EntitlementsStep_RunTwice_WritesEachOnce_ReportMatches()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements);
        await StoreFixtureAgreementsAsync(tenant);
        var expected = AgreementFixtureData.MigrationReport;

        // Act
        var first = await RunEntitlementsStepAsync(tenant);
        var second = await RunEntitlementsStepAsync(tenant);
        var verified = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementShapeState>().EntitlementsVerifiedAsync());

        // Assert
        var report = expected["entitlements"];
        Assert.Equal(report["agreementsRead"].GetValue<int>(), first.AgreementsRead);
        Assert.Equal(report["writtenIds"].AsArray().Select(id => id.GetValue<string>()), first.WrittenIds);
        Assert.Equal(report["skippedNoHoursIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedNoHoursIds);
        Assert.Equal(report["skippedAlreadyMigratedIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedAlreadyMigratedIds);
        Assert.Equal(report["balanceChecks"].GetValue<int>(), first.Balances.Count);
        Assert.Equal(0, first.Mismatches);
        Assert.Equal(
            report["balances"].AsArray().Select(check => $"{check["agreement"]} {check["date"]} {check["after"]?["usedMinutes"]?.GetValue<double>()} {check["after"]?["overageMinutes"]?.GetValue<double>()}"),
            first.Balances.Select(check => $"{check.AgreementId} {check.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} {check.After?.UsedMinutes} {check.After?.OverageMinutes}"));

        var rerun = expected["entitlementsRerun"];
        Assert.Equal(rerun["written"].GetValue<int>(), second.WrittenIds.Count);
        Assert.Equal(rerun["skippedAlreadyMigrated"].GetValue<int>(), second.SkippedAlreadyMigratedIds.Count);
        Assert.Equal(rerun["mismatches"].GetValue<int>(), second.Mismatches);
        Assert.True(verified);
    }

    private async Task StoreFixtureAgreementsAsync(PsaTenant tenant)
        => await _host.InTenantAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();

            foreach (var agreement in AgreementFixtureData.MigrationAgreements())
            {
                await store.CreateAsync(agreement, TestContext.Current.CancellationToken);
            }
        });

    private Task<AgreementEntitlementsReport> RunEntitlementsStepAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, services => ((AgreementEntitlementsStep)services.GetServices<IResumableStep>()
            .Single(step => step.Name == AgreementEntitlementsStep.StepName))
            .RunAsync(AgreementFixtureData.MigrationNow, providers: [AgreementFixtureData.MigrationUsageProvider()], cancellationToken: TestContext.Current.CancellationToken));
}
