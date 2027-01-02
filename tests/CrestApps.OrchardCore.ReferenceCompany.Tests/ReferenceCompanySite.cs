using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the reference company in it.
/// </summary>
public class ReferenceCompanySite : IAsyncLifetime
{
    /// <summary>
    /// The tenant the company is in.
    /// </summary>
    public const string Tenant = ShellSettings.DefaultShellName;

    /// <summary>
    /// Gets the layers the site has; empty means all of them.
    /// </summary>
    protected virtual IReadOnlyList<string> Layers => [];

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets the source tables.
    /// </summary>
    public ReferenceTables Tables { get; } = ReferenceTables.Load();

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
        => Host = await StartAsync(Layers);

    /// <summary>
    /// Starts a host with the company in its Default tenant.
    /// </summary>
    public static async Task<OrchardTestHost> StartAsync(IReadOnlyList<string> layers)
    {
        var host = await StartAsync((TenantSnapshot)null);

        try
        {
            await host.SetupTenantAsync(Tenant, OrchardTestHost.BlankRecipe);
            await ReferenceCompany.SeedAsync(host, Tenant, new ReferenceCompanyOptions { Layers = layers });
        }
        catch
        {
            await host.DisposeAsync();

            throw;
        }

        return host;
    }

    /// <summary>
    /// Starts a host with a snapshot of the company, or an empty one without.
    /// </summary>
    public static Task<OrchardTestHost> StartAsync(TenantSnapshot snapshot)
        => OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ReferenceCompanySite).Assembly,
            Name = "company",
            SiteTimeZone = ReferenceCompanyOptions.TimeZone,
            RunBackgroundTasks = false,
            Clock = SimulationClock.StandingAt(SimulationClock.ToUtc(ReferenceCompanyOptions.DefaultMoment, ReferenceCompanyOptions.TimeZone)),
            Outbound = new OutboundRecorder(),
            Snapshot = snapshot,
        });

    /// <summary>
    /// Runs an operation in the site.
    /// </summary>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(Tenant, operation);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }
}
