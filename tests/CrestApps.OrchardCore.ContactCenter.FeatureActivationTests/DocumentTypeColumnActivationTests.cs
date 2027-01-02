using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Data.Migration.Records;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

/// <summary>
/// Turns the contact center on in one step on a new site. The omnichannel address list is saved under a type name of
/// 256 characters, one more than the data layer's <c>Document.Type</c> column holds. SQL Server refused it when a later
/// migration's query sent it to the database before the column was widened, and that one failure rolled back every
/// migration of the activation, again at every start. SQLite enforces no length, so set
/// <see cref="TestDatabase.SqlServerConnectionVariable"/> to run this against the database that does.
/// </summary>
public sealed class DocumentTypeColumnActivationTests
{
    /// <summary>
    /// The length YesSql declares the document table's <c>Type</c> column with.
    /// </summary>
    private const int DataLayerTypeLength = 255;

    [Fact]
    public async Task WithContactCenterAndVoice_OnANewSite_EveryMigrationIsRecorded_AndAnAddressIsSaved()
    {
        // Arrange
        await using var host = await ContactCenterFeatureActivationHost.StartAsync();

        // Act
        var tenant = await host.CreateTenantAsync(new ContactCenterTenantProfile
        {
            Id = "document-type-column",
            ProviderProfile = "none",
            Features = [ContactCenterConstants.Feature.Area, ContactCenterConstants.Feature.Voice],
        });

        // Assert
        var missing = await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var record = await services.GetRequiredService<ISession>().Query<DataMigrationRecord>().FirstOrDefaultAsync();
            var recorded = record.DataMigrations
                .Where(migration => migration.Version > 0)
                .Select(migration => migration.DataMigrationClass)
                .ToHashSet(StringComparer.Ordinal);

            return services.GetServices<IDataMigration>()
                .Select(migration => migration.GetType().FullName)
                .Where(name => name.StartsWith("CrestApps.OrchardCore.Omnichannel.", StringComparison.Ordinal)
                    || name.StartsWith("CrestApps.OrchardCore.ContactCenter.", StringComparison.Ordinal))
                .Where(name => !recorded.Contains(name))
                .ToArray();
        });

        Assert.Empty(missing);

        await host.ExecuteInTenantScopeAsync(tenant, async services =>
            await services.GetRequiredService<ICatalog<OmnichannelChannelEndpoint>>().CreateAsync(new OmnichannelChannelEndpoint
            {
                ItemId = "document-type-column",
                DisplayText = "Main line",
            }));

        // Read from the database: the catalog answers from its cache.
        var storedLength = await host.ExecuteInTenantScopeAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<IStore>();
            var dialect = store.Configuration.SqlDialect;
            var table = dialect.QuoteForTableName(
                store.Configuration.TablePrefix + store.Configuration.TableNameConvention.GetDocumentTable(string.Empty),
                store.Configuration.Schema);
            var column = dialect.QuoteForColumnName("Type");

            await using var connection = store.Configuration.ConnectionFactory.CreateConnection();
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT MAX({(TestDatabase.IsSqlServer ? "LEN" : "LENGTH")}({column})) FROM {table} WHERE {column} LIKE '%{nameof(OmnichannelChannelEndpoint)}%'";

            return Convert.ToInt32(await command.ExecuteScalarAsync());
        });

        Assert.True(storedLength > DataLayerTypeLength, $"The address list's stored type name has {storedLength} characters, so this test no longer covers a name the data layer's column cannot hold.");
    }
}
