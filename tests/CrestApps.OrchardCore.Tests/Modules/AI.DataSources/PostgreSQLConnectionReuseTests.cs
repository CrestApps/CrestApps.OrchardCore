using CrestApps.Core;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Models;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Services;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Framework.Mvc;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.DataSources;

/// <summary>
/// A chat turn reads a data source by the ids its search found, so a read is a small query many times a minute. Each one
/// built a connection pool, signed in to the server, and threw both away.
/// </summary>
public sealed class PostgreSQLConnectionReuseTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadByIdsAsync_AgainAndAgain_SignsInOnce(bool ownConnectionString)
    {
        // Arrange: the data source's own connection string, and the one the host configured for all of them.
        using var server = new FakePostgreSqlServer();
        using var services = CreateServices(ownConnectionString ? null : server.ConnectionString());
        var dataSource = Source(ownConnectionString ? server.ConnectionString() : null);

        // Act: each read in a scope of its own, as each chat turn is.
        for (var read = 0; read < 3; read++)
        {
            Assert.Equal(["1"], await ReadAsync(services, dataSource));
        }

        // Assert
        Assert.Equal(1, server.Connections);
    }

    [Fact]
    public async Task ReadByIdsAsync_AfterTheServerClosedTheConnection_SignsInAgain()
    {
        // Arrange: the connection of the first read waits in the pool while the server restarts.
        using var server = new FakePostgreSqlServer();
        using var services = CreateServices(sharedConnectionString: null);
        var dataSource = Source(server.ConnectionString());
        await ReadAsync(services, dataSource);
        server.CloseConnections();

        // Act
        var keys = await ReadAsync(services, dataSource);

        // Assert
        Assert.Equal(["1"], keys);
        Assert.Equal(2, server.Connections);
    }

    [Fact]
    public async Task ReadByIdsAsync_FromAServerThatStopsAnswering_TimesOutOnce()
    {
        // Arrange
        using var server = new FakePostgreSqlServer();
        using var services = CreateServices(sharedConnectionString: null);
        var dataSource = Source(server.ConnectionString() + ";Command Timeout=1;Cancellation Timeout=100");
        await ReadAsync(services, dataSource);
        server.IsSilent = true;

        // Act
        var exception = await Assert.ThrowsAsync<NpgsqlException>(() => ReadAsync(services, dataSource));

        // Assert: the chat waited for one timeout, not for two.
        Assert.IsType<TimeoutException>(exception.InnerException);
        Assert.Equal(2, server.Queries);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task ReadByIdsAsync_AfterATypeWasAddedToTheDatabase_LooksUpTheTypesOnceMore(int answersOfAnUnknownType, bool isRead)
    {
        // Arrange: the pool learned the types at its first read, and has one connection.
        using var server = new FakePostgreSqlServer();
        using var services = CreateServices(sharedConnectionString: null);
        var dataSource = Source(server.ConnectionString() + ";Maximum Pool Size=1;Timeout=2");
        await ReadAsync(services, dataSource);
        server.AnswersOfAnUnknownType = answersOfAnUnknownType;

        // Act
        var exception = await Record.ExceptionAsync(async () => Assert.Equal(["1"], await ReadAsync(services, dataSource)));

        // Assert: a type that stays unknown is an error, as it is for a new connection.
        Assert.Equal(isRead ? null : typeof(InvalidCastException), exception?.GetType());
    }

    [Fact]
    public async Task AChatReadsWhileASyncEmbedsADocument_WhenThePoolHasOneConnection()
    {
        // Arrange: the sync has its first document, and its connection waits for the next one.
        using var server = new FakePostgreSqlServer();
        using var services = CreateServices(sharedConnectionString: null);
        var dataSource = Source(server.ConnectionString() + ";Maximum Pool Size=1;Timeout=2");
        await using var scope = services.CreateAsyncScope();
        await using var sync = CreateHandler(scope).ReadAsync(dataSource, TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Assert.True(await sync.MoveNextAsync());

        // Act
        var keys = await ReadAsync(services, dataSource);

        // Assert: the sync has a connection of its own.
        Assert.Equal(["1"], keys);
        Assert.False(await sync.MoveNextAsync());
        Assert.Equal(2, server.Connections);
    }

    [Fact]
    public async Task AChatWorksOnOneDocument_WhileAnotherReads_WhenThePoolHasOneConnection()
    {
        // Arrange
        using var server = new FakePostgreSqlServer();
        using var services = CreateServices(sharedConnectionString: null);
        var dataSource = Source(server.ConnectionString() + ";Maximum Pool Size=1;Timeout=2");
        await using var scope = services.CreateAsyncScope();
        await using var first = CreateHandler(scope).ReadByIdsAsync(dataSource, ["1"], TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Assert.True(await first.MoveNextAsync());

        // Act
        var keys = await ReadAsync(services, dataSource);

        // Assert
        Assert.Equal(["1"], keys);
        Assert.Equal(1, server.Connections);
    }

    private static PostgreSQLAIDataSourceSourceHandler CreateHandler(AsyncServiceScope scope)
        => ActivatorUtilities.CreateInstance<PostgreSQLAIDataSourceSourceHandler>(scope.ServiceProvider);

    private static async Task<string[]> ReadAsync(ServiceProvider services, AIDataSource dataSource)
    {
        await using var scope = services.CreateAsyncScope();
        var handler = CreateHandler(scope);
        var keys = new List<string>();

        await foreach (var document in handler.ReadByIdsAsync(dataSource, ["1"], TestContext.Current.CancellationToken))
        {
            keys.Add(document.Key);
        }

        return [.. keys];
    }

    // The services as the module registers them, on the default tenant of a host that allows a private network.
    private ServiceProvider CreateServices(string sharedConnectionString)
    {
        var services = new ServiceCollection();
        new Startup(new PassThroughStringLocalizer<Startup>()).ConfigureServices(services);

        services.AddLogging();
        services.AddSingleton<IClock>(new FixedClock());
        services.AddSingleton<IDataProtectionProvider>(_protection);
        services.AddSingleton<IShellConfiguration>(new TestShellConfiguration(new ConfigurationBuilder().Build()));
        services.AddSingleton(new ShellSettings { Name = ShellSettings.DefaultShellName });
        services.AddSingleton(Options.Create(new AIEgressOptions { AllowPrivateNetwork = true }));
        services.AddSingleton(Options.Create(new PostgreSQLDataSourceOptions { ConnectionString = sharedConnectionString }));

        return services.BuildServiceProvider();
    }

    private AIDataSource Source(string connectionString)
    {
        var dataSource = new AIDataSource { ItemId = "ds-pg", Source = AIDataSourceSourceTypes.PostgreSQL, DisplayText = "Articles", TitleFieldName = "title" };
        dataSource.Put(new PostgreSQLSourceMetadata
        {
            TableName = "public.articles",
            ConnectionString = connectionString is null ? null : _protection.CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose).Protect(connectionString),
        });

        return dataSource;
    }
}
