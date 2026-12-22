using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Data.Migration;
using OrchardCore.Data.Migration.Records;
using OrchardCore.Documents;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// The agreements' migration steps (WP06-T03 and T05; recipe R7, decision D-19) on a real tenant and database, against
/// the golden migration fixture: today's agreements are stored as the recipe step imports them, each step runs twice,
/// and the reports and the written records match the fixture. A tenant whose database is as the first release of
/// Agreements left it (migration version 1) upgrades to the current shape and gets its entitlements from its hours.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class AgreementMigrationTests
{
    private readonly AgreementsTestHost _host;

    public AgreementMigrationTests(AgreementsTestHost host)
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

    [Fact]
    public async Task UpgradeFromTheFirstRelease_AddsTheNewTables_WritesEntitlementsFromHours()
    {
        // Arrange: the fixture's agreements (hours, no entitlements) in a database put back to the first release of
        // Agreements: the agreement index alone, in its first shape, migration version 1, and no step asked for.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements);
        await StoreFixtureAgreementsAsync(tenant);
        await _host.InTenantAsync(tenant, PutBackTheFirstReleaseAsync);
        var firstVersion = await _host.InTenantAsync(tenant, MigrationVersionAsync);

        // Act: the migrations run as when the upgraded site starts, then the step the background task runs.
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IDataMigrationManager>().UpdateAsync(AgreementsConstants.Features.Agreements));
        var asked = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ResumableSteps>().IsPendingAsync(AgreementEntitlementsStep.StepName));
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ResumableSteps>().RunPendingAsync(services.GetServices<IResumableStep>(), NullLogger.Instance, TestContext.Current.CancellationToken));

        // Assert: the current shape, every agreement with hours has the entitlement written from them, and the new tables
        // take records.
        var (version, pending, verified, agreements, indexed) = await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();

            return (
                await MigrationVersionAsync(services),
                await services.GetRequiredService<ResumableSteps>().IsPendingAsync(AgreementEntitlementsStep.StepName),
                await services.GetRequiredService<IAgreementShapeState>().EntitlementsVerifiedAsync(),
                (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList(),
                await session.QueryIndex<AgreementIndex>(index => index.Kind == null, collection: AgreementsConstants.CollectionName).CountAsync(TestContext.Current.CancellationToken));
        });
        var typeId = await _host.InTenantAsync(tenant, async services =>
        {
            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            type.Name = "Managed services";
            type.Kind = AgreementKinds.RecurringService;
            type.TermMonths = 12;
            type.Currency = "USD";
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            return type.ItemId;
        });
        var typeIndexed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISession>()
            .QueryIndex<AgreementTypeIndex>(index => index.ItemId == typeId, collection: AgreementsConstants.CollectionName)
            .CountAsync(TestContext.Current.CancellationToken));

        var fixture = AgreementFixtureData.MigrationAgreements();
        Assert.Equal(1, firstVersion);
        Assert.True(asked, "Upgrading from version 1 didn't ask for the entitlements step.");
        Assert.Equal(5, version);
        Assert.False(pending);
        Assert.True(verified);
        Assert.Equal(fixture.Count, agreements.Count);
        Assert.Equal(fixture.Count, indexed);
        Assert.Equal(1, typeIndexed);

        foreach (var agreement in agreements)
        {
            var before = fixture.Single(item => item.ItemId == agreement.ItemId);

            if (before.Hours is { Hours: > 0 })
            {
                var entitlement = Assert.Single(agreement.Entitlements);
                Assert.Equal(EntitlementKind.Hours, entitlement.Kind);
                Assert.Equal(before.Hours.Hours * 60, entitlement.Amount);
                Assert.True(AgreementEntitlementMapping.IsHoursCopy(agreement), $"{agreement.ItemId} doesn't hold a copy of its hours.");
            }
            else
            {
                Assert.Empty(agreement.Entitlements ?? []);
            }

            // The hours are never changed.
            Assert.Equal(before.Hours?.Hours, agreement.Hours?.Hours);
        }
    }

    [Fact]
    public async Task TermsMigration_SameAgreementAsBefore()
    {
        // Arrange (Tickets brings the ticket terms and the step that writes them as coverage rules)
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, CrestApps.OrchardCore.Tickets.TicketsConstants.Features.Tickets);
        await StoreFixtureAgreementsAsync(tenant);
        var expected = AgreementFixtureData.MigrationReport;
        var probes = AgreementFixtureData.MigrationInput["coverageProbes"].AsArray()
            .Select(probe => new CrestApps.OrchardCore.Tickets.Agreements.TicketCoverageProbe(probe["id"].GetValue<string>(), probe["account"].GetValue<string>(), probe["desk"].GetValue<string>(), probe["ticketType"].GetValue<string>()))
            .ToList();
        var workDate = new DateOnly(2026, 12, 3);

        // Act
        var first = await RunCoverageStepAsync(tenant, workDate, probes);
        var second = await RunCoverageStepAsync(tenant, workDate, probes);

        // Assert: every lookup takes the agreement it took before, except the one the most specific rule changes by
        // design (fixture interpretation M5); a second run writes nothing.
        var report = expected["coverage"];
        Assert.Equal(report["writtenIds"].AsArray().Select(id => id.GetValue<string>()), first.WrittenIds);
        Assert.Equal(report["skippedNoTermsIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedNoTermsIds);
        Assert.Equal(report["skippedAlreadyMigratedIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedAlreadyMigratedIds);
        Assert.Equal(
            report["probes"].AsArray().Select(probe => $"{probe["probe"]} {probe["before"]} {probe["after"]} {probe["afterReason"]}"),
            first.Probes.Select(probe => $"{probe.Probe} {probe.Before} {probe.After} {probe.AfterReason}"));
        Assert.Equal(report["coverageChanges"].GetValue<int>(), first.CoverageChanges);
        Assert.All(first.Probes.Where(probe => probe.Probe != "acme-hw-incident"), probe => Assert.False(probe.Changed));
        Assert.True(first.Verified);
        Assert.Empty(second.WrittenIds);
        Assert.Equal(expected["coverageRerun"]["skippedAlreadyMigrated"].GetValue<int>(), second.SkippedAlreadyMigratedIds.Count);
    }

    private Task<AgreementCoverageReport> RunCoverageStepAsync(TestTenant tenant, DateOnly workDate, IReadOnlyList<CrestApps.OrchardCore.Tickets.Agreements.TicketCoverageProbe> probes)
        => _host.InTenantAsync(tenant, services => ((CrestApps.OrchardCore.Tickets.Agreements.TicketAgreementCoverageStep)services.GetServices<IResumableStep>()
            .Single(step => step.Name == CrestApps.OrchardCore.Tickets.Agreements.TicketAgreementCoverageStep.StepName))
            .RunAsync(workDate, probes, TestContext.Current.CancellationToken));

    private async Task StoreFixtureAgreementsAsync(TestTenant tenant)
        => await _host.InTenantAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();

            foreach (var agreement in AgreementFixtureData.MigrationAgreements())
            {
                await store.CreateAsync(agreement, TestContext.Current.CancellationToken);
            }
        });

    private Task<AgreementEntitlementsReport> RunEntitlementsStepAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => ((AgreementEntitlementsStep)services.GetServices<IResumableStep>()
            .Single(step => step.Name == AgreementEntitlementsStep.StepName))
            .RunAsync(AgreementFixtureData.MigrationNow, providers: [AgreementFixtureData.MigrationUsageProvider()], cancellationToken: TestContext.Current.CancellationToken));

    // Puts the tenant's database back to the first release of Agreements: the index tables later releases add are
    // dropped, the agreement index is made again in its first shape with the same rows, the Agreements migration is set
    // back to version 1, and the steps a new tenant asks for are forgotten.
    private static async Task PutBackTheFirstReleaseAsync(IServiceProvider services)
    {
        const string collection = AgreementsConstants.CollectionName;

        var session = services.GetRequiredService<ISession>();
        var configuration = session.Store.Configuration;
        var transaction = await session.BeginTransactionAsync();
        var dialect = configuration.SqlDialect;
        var table = dialect.QuoteForTableName(configuration.TablePrefix + configuration.TableNameConvention.GetIndexTable(typeof(AgreementIndex), collection), configuration.Schema);
        var rows = (await transaction.Connection.QueryAsync<FirstReleaseRow>(
            $"SELECT DocumentId, ItemId, Number, Name, Status, AccountId FROM {table}",
            transaction: transaction)).ToList();

        var schema = new SchemaBuilder(configuration, transaction);
        await schema.DropMapIndexTableAsync<LeasedWorkItemIndex>(collection);
        await schema.DropMapIndexTableAsync<AgreementAmendmentIndex>(collection);
        await schema.DropMapIndexTableAsync<AgreementCoverageIndex>(collection);
        await schema.DropMapIndexTableAsync<AgreementTypeIndex>(collection);
        await schema.DropMapIndexTableAsync<AgreementIndex>(collection);
        await AgreementsIndexSchema.CreateAgreementIndexAsync(schema);

        foreach (var row in rows)
        {
            await transaction.Connection.ExecuteAsync(
                $"INSERT INTO {table} (DocumentId, ItemId, Number, Name, Status, AccountId) VALUES (@DocumentId, @ItemId, @Number, @Name, @Status, @AccountId)",
                row,
                transaction);
        }

        var record = await session.Query<DataMigrationRecord>().FirstOrDefaultAsync(TestContext.Current.CancellationToken);
        record.DataMigrations.Single(migration => migration.DataMigrationClass.EndsWith(".AgreementsMigrations", StringComparison.Ordinal)).Version = 1;
        await session.SaveAsync(record);

        var steps = services.GetRequiredService<IDocumentManager<ResumableStepsDocument>>();
        var pending = await steps.GetOrCreateMutableAsync();
        pending.Pending.Clear();
        await steps.UpdateAsync(pending);
    }

    private static async Task<int> MigrationVersionAsync(IServiceProvider services)
        => (await services.GetRequiredService<ISession>().Query<DataMigrationRecord>().FirstOrDefaultAsync(TestContext.Current.CancellationToken))
            .DataMigrations.Single(migration => migration.DataMigrationClass.EndsWith(".AgreementsMigrations", StringComparison.Ordinal)).Version ?? 0;

    private sealed class FirstReleaseRow
    {
        public long DocumentId { get; set; }

        public string ItemId { get; set; }

        public string Number { get; set; }

        public string Name { get; set; }

        public string Status { get; set; }

        public string AccountId { get; set; }
    }
}
