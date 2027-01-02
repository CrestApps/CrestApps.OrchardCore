using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Core.Indexes;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Migrations;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// SEC-P10 i, second review: feed secrets stored before they were hashed get their hash and protected copy. Bug: on an
/// upgrade from a build before Staff, the portal's one-time backfill ran on the start that turned Staff on, before the
/// workers moved to the Staff collection, found none and never ran again; the workers then moved with their plain
/// secret only. The backfill also read every worker at once and committed once. Issue #1802: it ran in a deferred task,
/// which a restart lost for good; it is a resumable step now.
/// </summary>
public sealed class WorkerFeedTokenBackfillTests
{
    private const string Legacy = "legacy-plain-feed-secret-0123456789abcdef";

    [Fact]
    public async Task AWorkerMovedToStaff_GetsTheHashOfItsPlainFeedSecret_AndItsAddressStillOpens()
    {
        // Arrange: a worker document of the build before Staff, with its feed secret in plain text.
        await using var harness = await CreateAsync();
        var cancellationToken = TestContext.Current.CancellationToken;
        var content = "{\"ItemId\":\"w-legacy\",\"DisplayName\":\"Ana\",\"Properties\":{\"WorkerPortalSettings\":{\"FeedToken\":\"" + Legacy + "\"}}}";

        // Act: the Workforce migration's move, on the migration's own session and transaction.
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<global::YesSql.ISession>();
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(harness.Store.Configuration, transaction);
            var table = schemaBuilder.Dialect.QuoteForTableName(
                schemaBuilder.TablePrefix + schemaBuilder.TableNameConvention.GetDocumentTable(WorkforceConstants.CollectionName),
                harness.Store.Configuration.Schema);

            await using (var insert = schemaBuilder.Connection.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText = $"INSERT INTO {table} (Id, Type, Content, Version) VALUES (900001, @type, @content, 1)";
                AddParameter(insert, "@type", WorkforceWorkersMove.LegacyTypeName);
                AddParameter(insert, "@content", content);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            await WorkforceWorkersMove.MoveAsync(schemaBuilder, harness.Store, session, services.GetRequiredService<IDataProtectionProvider>());
        });

        // Assert
        var settings = await ReadSettingsAsync(harness, "w-legacy");
        var feed = await harness.RunAsync(services => services.GetRequiredService<IWorkerFeedService>().WriteAsync(Legacy), commit: false);

        Assert.Equal(PortalSecrets.Hash(Legacy), settings.FeedTokenHash);
        Assert.False(string.IsNullOrEmpty(settings.ProtectedFeedToken));
        Assert.NotNull(feed);
    }

    [Fact]
    public async Task ShowingAPlainFeedSecret_GivesItItsHashAndProtectedCopy()
    {
        // Arrange: a worker the backfill never reached.
        await using var harness = await CreateAsync();
        var team = await WorkforceTests.AddTeamAsync(harness, "Front desk", TeamKind.Team);
        var ana = await PlanningKit.AddMemberAsync(harness, "Ana", team, worker => worker.Put(new WorkerPortalSettings { FeedToken = Legacy }));

        // Act
        var shown = await harness.RunAsync(async services => await services.GetRequiredService<IWorkerFeedService>().GetTokenAsync(await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(ana.ItemId), renew: false));

        // Assert: the same address, now stored hashed.
        var settings = await ReadSettingsAsync(harness, ana.ItemId);

        Assert.Equal(Legacy, shown);
        Assert.Equal(PortalSecrets.Hash(Legacy), settings.FeedTokenHash);
        Assert.False(string.IsNullOrEmpty(settings.ProtectedFeedToken));
    }

    [Fact]
    public async Task TheBackfill_ReachesEveryWorkerWithAPlainSecret_AndLeavesTheOthersAlone()
    {
        // Arrange: more workers than one pass visits, one of them already hashed and one without a feed.
        await using var harness = await CreateAsync();
        var ids = await AddWorkersAsync(harness, 5);
        await harness.RunAsync(async services => await services.GetRequiredService<IWorkerFeedService>().GetTokenAsync(await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(ids[0]), renew: true));
        var renewed = (await ReadSettingsAsync(harness, ids[0])).FeedTokenHash;

        // Act
        var passes = await RunToEndAsync(harness);

        // Assert
        Assert.True(passes > 1);
        Assert.Equal(renewed, (await ReadSettingsAsync(harness, ids[0])).FeedTokenHash);
        Assert.Equal(ids.Skip(1), await UpgradedAsync(harness, ids));
    }

    [Fact]
    public async Task ARunStoppedPartWay_GoesOnFromItsCursor()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var ids = await AddWorkersAsync(harness, 5);
        var document = new ResumableStepsDocument { Pending = { [WorkerFeedTokenBackfill.StepName] = new ResumableStepContext() } };

        // Act: the site stops after the first pass, and one of its workers is put back as they were.
        var pending = await PassAsync(harness, document);
        var afterFirst = await UpgradedAsync(harness, ids);

        await harness.RunAsync(async services =>
        {
            var workers = services.GetRequiredService<IStaffMemberManager>();
            var worker = await workers.FindByIdAsync(ids[0]);

            worker.Put(new WorkerPortalSettings { FeedToken = Secret(0) });
            await workers.UpdateAsync(worker);
        });

        while (await PassAsync(harness, document))
        {
        }

        // Assert: the next passes start after them.
        Assert.True(pending);
        Assert.Equal(ids.Take(2), afterFirst);
        Assert.Equal(ids.Skip(1), await UpgradedAsync(harness, ids));
    }

    [Fact]
    public async Task ASecondFullRun_ChangesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await AddWorkersAsync(harness, 3);
        await RunToEndAsync(harness);
        var before = await ResumableStepKit.SnapshotAsync(harness.Store, StaffConstants.CollectionName);

        // Act
        await RunToEndAsync(harness);

        // Assert
        Assert.Equal(before, await ResumableStepKit.SnapshotAsync(harness.Store, StaffConstants.CollectionName));
    }

    [Fact]
    public async Task AWorkerThatCannotBeRead_IsSkippedAndLogged()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var ids = await AddWorkersAsync(harness, 4);
        var logger = new RecordingLogger<WorkerFeedTokenBackfill>();
        await ResumableStepKit.CorruptAsync<StaffMemberIndex>(harness.Store, StaffConstants.CollectionName, ids[1]);

        // Act
        await RunToEndAsync(harness, logger);

        // Assert
        Assert.Equal([ids[0], ids[2], ids[3]], await UpgradedAsync(harness, [ids[0], ids[2], ids[3]]));
        Assert.Contains(ids[1], Assert.Single(logger.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    private static string Secret(int number)
        => $"{Legacy}-{number}";

    // Workers with a plain secret, in the order the step visits them.
    private static async Task<string[]> AddWorkersAsync(CalendarTestHarness harness, int workers)
    {
        var team = await WorkforceTests.AddTeamAsync(harness, "Front desk", TeamKind.Team);
        var ids = Enumerable.Range(0, workers).Select(number => $"worker-{number}").ToArray();

        for (var number = 0; number < workers; number++)
        {
            var itemId = ids[number];
            var token = Secret(number);

            await PlanningKit.AddMemberAsync(harness, "Worker " + number, team, member =>
            {
                member.ItemId = itemId;
                member.Put(new WorkerPortalSettings { FeedToken = token });
            });
        }

        return ids;
    }

    private static async Task<string[]> UpgradedAsync(CalendarTestHarness harness, string[] ids)
    {
        var upgraded = new List<string>();

        foreach (var itemId in ids)
        {
            var settings = await ReadSettingsAsync(harness, itemId);

            if (settings.FeedTokenHash == PortalSecrets.Hash(Secret(int.Parse(itemId[^1..], CultureInfo.InvariantCulture))) && !string.IsNullOrEmpty(settings.ProtectedFeedToken))
            {
                upgraded.Add(itemId);
            }
        }

        return [.. upgraded];
    }

    private static WorkerFeedTokenBackfill Step(IServiceProvider services, ILogger<WorkerFeedTokenBackfill> logger = null)
        => new(services.GetRequiredService<global::YesSql.ISession>(), services.GetRequiredService<IDataProtectionProvider>(), logger ?? services.GetRequiredService<ILogger<WorkerFeedTokenBackfill>>()) { BatchSize = 2 };

    private static Task<bool> PassAsync(CalendarTestHarness harness, ResumableStepsDocument document)
        => harness.RunAsync(services => ResumableStepKit.PassAsync(document, Step(services)));

    private static Task<int> RunToEndAsync(CalendarTestHarness harness, ILogger<WorkerFeedTokenBackfill> logger = null)
        => harness.RunAsync(services => ResumableStepKit.RunToEndAsync(Step(services, logger)));

    private static Task<WorkerPortalSettings> ReadSettingsAsync(CalendarTestHarness harness, string workerId)
    {
        return harness.RunAsync(
            async services => (await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(workerId)).TryGet<WorkerPortalSettings>(out var settings) ? settings : null,
            commit: false);
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();

        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static Task<CalendarTestHarness> CreateAsync()
    {
        return WorkforceTests.CreateAsync(services =>
        {
            services.AddDistributedMemoryCache();
            services.AddWorkforceTimeOffCore();
            services.AddWorkforcePortalCore();
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        });
    }
}
