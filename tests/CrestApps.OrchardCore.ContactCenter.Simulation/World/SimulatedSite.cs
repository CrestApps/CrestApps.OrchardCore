using System.Globalization;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Extensions;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A real site with the Contact Center, on a clock a run moves and with the simulated carrier. One site is used for many runs,
/// one after the other: each starts with the same empty contact center.
/// </summary>
public sealed class SimulatedSite : IAsyncDisposable
{
    /// <summary>
    /// The name of the tenant the runs use.
    /// </summary>
    public const string TenantName = "Simulated";

    private static readonly string[] _features =
    [
        ContactCenterConstants.Feature.Area,
        ContactCenterConstants.Feature.Agents,
        ContactCenterConstants.Feature.Queues,
        ContactCenterConstants.Feature.Voice,
        ContactCenterConstants.Feature.InboundVoice,
        ContactCenterConstants.Feature.EntryPoints,
        ContactCenterConstants.Feature.Dialer,
        ContactCenterConstants.Feature.DialerPaced,
    ];

    private OrchardTestHost _host;
    private string _database;
    private byte[] _emptyDatabase;

    private SimulatedSite(DateTimeOffset start, ICarrierFace face)
    {
        Face = face;
        Queue = new SimulationQueue(start);
        Lock = new SimulatedDistributedLock(Queue.Clock);
    }

    /// <summary>
    /// Gets what is going to happen in the run.
    /// </summary>
    public SimulationQueue Queue { get; private set; }

    /// <summary>
    /// Gets the locks of the run.
    /// </summary>
    public SimulatedDistributedLock Lock { get; private set; }

    /// <summary>
    /// Gets the errors the site logs.
    /// </summary>
    public SiteErrors Errors { get; } = new();

    /// <summary>
    /// Gets the carrier of the run.
    /// </summary>
    public SimulatedCarrier Carrier { get; private set; }

    /// <summary>
    /// Gets how the site sees the carrier.
    /// </summary>
    public ICarrierFace Face { get; }

    /// <summary>
    /// Gets the address of the site.
    /// </summary>
    public Uri Address { get; private set; }

    /// <summary>
    /// Starts a site.
    /// </summary>
    /// <param name="start">The moment the clock stands at while the site is set up.</param>
    /// <param name="face">How the site sees the carrier; through contracts alone when it isn't given.</param>
    /// <returns>The site.</returns>
    public static async Task<SimulatedSite> StartAsync(DateTimeOffset start, ICarrierFace face = null)
    {
        var site = new SimulatedSite(start, face ?? new ContractFace());

        site._host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SimulatedSite).Assembly,
            Name = "call-simulation",
            RunBackgroundTasks = false,
            SiteTimeZone = "America/New_York",
            Configuration = { ["Logging:LogLevel:Default"] = SiteErrors.Level.ToString(), ["Logging:Console:LogLevel:Default"] = "None" },
            ConfigureServices = services => services.AddSingleton<ILoggerProvider>(site.Errors),
            ConfigureOrchard = builder => builder.ConfigureServices(site.AddServices, order: int.MaxValue - 1),
        });

        await site._host.AddTenantAsync(TenantName, TenantName.ToLowerInvariant());
        await site._host.SetupTenantAsync(TenantName, OrchardTestHost.BlankRecipe, [.. _features, .. site.Face.Features]);
        site.Address = new Uri(site._host.BaseAddress, $"{TenantName.ToLowerInvariant()}/");

        // Started once, so that what the first start writes is in the copy every run begins with.
        await site.InScopeAsync(site.Face.SetUpAsync);
        await site.InScopeAsync(services => SimulatedContactCenter.CreateAsync(services, site.Face.ProviderName));
        await site.InScopeAsync(SimulatedContactCenter.ConfirmRulesAsync);
        await site.RunPendingAsync();
        await site.ReleaseAsync();
        site._database = Path.Combine(site._host.ContentRootPath, "Sites", TenantName, "OrchardCore.db");
        site._emptyDatabase = await File.ReadAllBytesAsync(site._database);

        return site;
    }

    /// <summary>
    /// Makes the site as it was before any run, at another moment.
    /// </summary>
    /// <param name="start">The moment the next run starts.</param>
    /// <param name="createCarrier">Creates the carrier of the next run.</param>
    public async Task ResetAsync(DateTimeOffset start, Func<SimulationQueue, SimulatedCarrier> createCarrier)
    {
        ArgumentNullException.ThrowIfNull(createCarrier);

        await ReleaseAsync();

        foreach (var companion in new[] { "-wal", "-shm", "-journal" })
        {
            File.Delete(_database + companion);
        }

        await File.WriteAllBytesAsync(_database, _emptyDatabase);

        Queue = new SimulationQueue(start);
        Lock = new SimulatedDistributedLock(Queue.Clock);
        Carrier = createCarrier(Queue);
        Face.Start(this);
    }

    private Task ReleaseAsync()
        => _host.ShellHost.ReleaseShellContextAsync(_host.GetSettings(TenantName), eventSource: false);

    private Task RunPendingAsync()
        => InScopeAsync(services => services.GetRequiredService<IContactCenterDeadlineScheduler>() is ContactCenterDeadlineScheduler deadlines
            ? deadlines.WhenIdleAsync()
            : Task.CompletedTask);

    /// <summary>
    /// Runs something in the site, in a scope of its own.
    /// </summary>
    /// <typeparam name="T">What it returns.</typeparam>
    /// <param name="action">What is run.</param>
    /// <returns>What it returned.</returns>
    public Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
        => _host.InTenantAsync(TenantName, action);

    /// <summary>
    /// Runs something in the site, in a scope of its own.
    /// </summary>
    /// <param name="action">What is run.</param>
    public Task InScopeAsync(Func<IServiceProvider, Task> action)
        => _host.InTenantAsync(TenantName, async services =>
        {
            await action(services);

            return true;
        });

    /// <summary>
    /// Reads everything that is stored, except the log of work that is still to do.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What is stored, by where it is.</returns>
    public async Task<IReadOnlyDictionary<string, string>> ReadDocumentsAsync(CancellationToken cancellationToken = default)
    {
        var documents = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);

        foreach (var table in await ReadAsync(connection, "SELECT name, name, name FROM sqlite_master WHERE type = 'table' AND name LIKE '%Document' AND sql LIKE '%Content%' AND sql LIKE '%Version%'", cancellationToken))
        {
            foreach (var (id, type, content) in await ReadAsync(connection, $"SELECT Id, Type, Content FROM \"{table.Id}\"", cancellationToken))
            {
                documents.Add($"{type.Split(',')[0].Split('.')[^1]} {table.Id}/{id}", content);
            }
        }

        return documents;
    }

    private static async Task<List<(string Id, string Type, string Content)>> ReadAsync(SqliteConnection connection, string query, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = query;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<(string, string, string)>();

        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add((Convert.ToString(reader[0], CultureInfo.InvariantCulture), Convert.ToString(reader[1], CultureInfo.InvariantCulture), Convert.ToString(reader[2], CultureInfo.InvariantCulture)));
        }

        return rows;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    private void AddServices(IServiceCollection services)
    {
        services.AddSingleton(this);
        services.Replace(ServiceDescriptor.Singleton<IClock>(_ => new SimulationClock(Queue.Clock)));
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_ => Queue.Clock));
        services.Replace(ServiceDescriptor.Singleton<IDistributedLock>(_ => Lock));
        services.Replace(ServiceDescriptor.Singleton<ILocalLock>(_ => Lock));

        Face.AddServices(services);
    }
}
