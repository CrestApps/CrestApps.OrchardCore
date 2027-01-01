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
        var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ReferenceCompanySite).Assembly,
            Name = "company",
            SiteTimeZone = ReferenceCompanyOptions.TimeZone,
            RunBackgroundTasks = false,
            Clock = SimulationClock.StandingAt(SimulationClock.ToUtc(ReferenceCompanyOptions.DefaultMoment, ReferenceCompanyOptions.TimeZone)),
            Outbound = new OutboundRecorder(),
        });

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
