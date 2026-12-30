using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// A 2.x site has no version of the module's migration, so it runs the first one. It indexed the restricted items in one
/// task that ran once; stopped part way, the rest stayed hidden from everyone but administrators. Every site now asks for
/// the background step, which goes on until no item is left.
/// </summary>
public sealed class ContentAccessControlMigrationsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Upgrading_AsksForTheStepThatIndexesTheRestrictedItems(bool from2x)
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-content-access-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            await store.InitializeAsync(TestContext.Current.CancellationToken);
            await using var session = store.CreateSession();
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var steps = new ResumableStepsDocument();
            var migrations = new ContentAccessControlMigrations(CheckoutMigrationTestHelper.Steps(steps))
            {
                SchemaBuilder = new SchemaBuilder(store.Configuration, transaction),
            };

            // Act
            var version = from2x ? await migrations.CreateAsync() : await migrations.UpdateFrom1Async();
            await transaction.CommitAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(2, version);
            Assert.True(steps.Pending.ContainsKey(RestrictedItemsReindexStep.StepName));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }
}
