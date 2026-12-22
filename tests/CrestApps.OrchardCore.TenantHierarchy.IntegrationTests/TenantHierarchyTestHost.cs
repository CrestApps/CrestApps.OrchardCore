using System.Diagnostics;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.TenantHierarchy.Core.Guards;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// Starts a real Orchard Core host with the tenant hierarchy guards, on a loopback port, so tests can create tenants,
/// run code inside them and drive them over HTTP.
/// </summary>
public sealed class TenantHierarchyTestHost : IAsyncDisposable
{
    private readonly OrchardTestHost _host;

    private TenantHierarchyTestHost(OrchardTestHost host)
    {
        _host = host;
        ShellHost = host.ShellHost;
        ShellSettingsManager = host.Services.GetRequiredService<IShellSettingsManager>();
    }

    /// <summary>
    /// Gets the host's shell host. It is the tenant hierarchy guard, and test code runs outside any tenant, so it may
    /// reach every tenant.
    /// </summary>
    public IShellHost ShellHost { get; }

    /// <summary>
    /// Gets the host's shell settings manager.
    /// </summary>
    public IShellSettingsManager ShellSettingsManager { get; }

    /// <summary>
    /// Gets the loopback port the host listens on.
    /// </summary>
    public int Port => _host.BaseAddress.Port;

    /// <summary>
    /// Starts the host.
    /// </summary>
    /// <param name="configuration">More application configuration entries.</param>
    public static async Task<TenantHierarchyTestHost> StartAsync(IReadOnlyDictionary<string, string> configuration = null)
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(TenantHierarchyTestHost).Assembly,
            Name = "th",
            ConfigureOrchard = orchardCore => orchardCore.AddTenantHierarchy(),
        };

        options.Configuration["TenantHierarchy:Scheme"] = "http";
        options.Configuration["TenantHierarchy:PlatformDomain"] = "localhost";

        // A pooled SQLite connection remembers the tables it saw when it was last used. One from before a parent's tables
        // were created reports "no such table" when it is used again while another connection writes, instead of waiting,
        // because SQLite cannot read the new list of tables from a locked file. A new connection waits for the lock.
        options.Configuration["OrchardCore:OrchardCore_Data_Sqlite:UseConnectionPooling"] = bool.FalseString;

        foreach (var entry in configuration ?? new Dictionary<string, string>())
        {
            options.Configuration[entry.Key] = entry.Value;
        }

        return new TenantHierarchyTestHost(await OrchardTestHost.StartAsync(options));
    }

    /// <summary>
    /// Returns the settings of a tenant, read without the guard's filtering.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    public ShellSettings GetSettings(string name)
    {
        var host = ShellHost is GuardedShellHost guarded ? guarded.Inner : ShellHost;

        return host.TryGetSettings(name, out var settings) ? settings : null;
    }

    /// <summary>
    /// Creates an uninitialized tenant with a host.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="host">The host, or <see langword="null"/> for a path prefix equal to the name.</param>
    public async Task<ShellSettings> CreateTenantAsync(string name, string host)
    {
        await _host.AddTenantAsync(name, host is null ? name : null, host);

        return GetSettings(name);
    }

    /// <summary>
    /// Sets a tenant up with a recipe and an administrator, from the tenant's own setup shell.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="recipeName">The setup recipe.</param>
    /// <param name="userName">The administrator user name.</param>
    /// <param name="password">The administrator password.</param>
    public Task SetupTenantAsync(string tenantName, string recipeName, string userName, string password)
        => _host.SetupTenantAsync(tenantName, recipeName, new TestAdministrator(userName, password));

    /// <summary>
    /// Runs an operation inside a tenant's scope, with an HTTP context, as a background job of that tenant would.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="operation">The operation.</param>
    public Task InTenantAsync(string tenantName, Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(tenantName, operation);

    /// <summary>
    /// Runs an operation inside a tenant's scope, with an HTTP context, and returns its result.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="operation">The operation.</param>
    public Task<T> InTenantAsync<T>(string tenantName, Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(tenantName, operation);

    /// <summary>
    /// Creates a browser that sends every request to this host and keeps cookies per host.
    /// </summary>
    public TestBrowser CreateBrowser()
        => new(Port);

    /// <summary>
    /// Waits until no tenant runs anything: no request, and no job a request left behind, such as the setup of a child
    /// tenant. A job keeps a scope of its tenant from the request that queued it until it ends.
    /// </summary>
    /// <param name="timeout">How long to wait at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when something still ran at the end of the timeout.</returns>
    public async Task<bool> WaitForIdleAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp();

        while (ShellHost.ListShellContexts().Any(context => context.ActiveScopes > 0))
        {
            if (Stopwatch.GetElapsedTime(started) > timeout)
            {
                return false;
            }

            await Task.Delay(100, cancellationToken);
        }

        return true;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // A job that still runs would use the services of a host that is gone, and log errors that hide the real one.
        await WaitForIdleAsync(TimeSpan.FromMinutes(1));
        await _host.DisposeAsync();
    }
}
