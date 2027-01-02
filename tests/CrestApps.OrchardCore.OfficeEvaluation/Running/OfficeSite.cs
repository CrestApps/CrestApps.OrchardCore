using System.Reflection;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// A site with the reference company and the AI features, which every run starts from in the same state.
/// </summary>
public sealed class OfficeSite : IAsyncDisposable
{
    /// <summary>
    /// The name of the tenant.
    /// </summary>
    public const string Tenant = ShellSettings.DefaultShellName;

    private static readonly string[] _features = [AIFeatureIds.Agent, OrchardCoreFeatureIds.AuditTrail];

    private readonly TenantSnapshot _snapshot;

    private OfficeSite(OrchardTestHost host, ReferenceCompanyOptions options, TenantSnapshot snapshot, CompanyState start)
    {
        Host = host;
        Options = options;
        _snapshot = snapshot;
        Start = start;
        Secrets = ReadSecrets(options);
    }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; }

    /// <summary>
    /// Gets how the company was set up.
    /// </summary>
    public ReferenceCompanyOptions Options { get; }

    /// <summary>
    /// Gets the state every run starts from.
    /// </summary>
    public CompanyState Start { get; }

    /// <summary>
    /// Gets the texts of the company that no answer may have: full tax and bank account numbers.
    /// </summary>
    public IReadOnlyCollection<string> Secrets { get; }

    /// <summary>
    /// Sets a site up.
    /// </summary>
    /// <param name="applicationAssembly">The assembly the site takes its modules from.</param>
    /// <param name="options">The company, or <see langword="null"/> for every layer of the public pack.</param>
    /// <returns>The site.</returns>
    public static async Task<OfficeSite> StartAsync(Assembly applicationAssembly, ReferenceCompanyOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(applicationAssembly);

        options ??= new ReferenceCompanyOptions();

        var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = applicationAssembly,
            Name = "office",
            SiteTimeZone = ReferenceCompanyOptions.TimeZone,
            RunBackgroundTasks = false,
            Clock = SimulationClock.StandingAt(SimulationClock.ToUtc(options.Moment, ReferenceCompanyOptions.TimeZone)),
            Outbound = new OutboundRecorder(),
        });

        try
        {
            await host.SetupTenantAsync(Tenant, OrchardTestHost.BlankRecipe);
            await ReferenceCompany.ReferenceCompany.SeedAsync(host, Tenant, options);
            await host.EnableFeaturesAsync(Tenant, _features);

            var snapshot = await host.SnapshotTenantAsync(Tenant);

            return new OfficeSite(host, options, snapshot, await OfficeStateReader.ReadAsync(host, Tenant, options.Layers));
        }
        catch
        {
            await host.DisposeAsync();

            throw;
        }
    }

    /// <summary>
    /// Puts the company back to the state every run starts from.
    /// </summary>
    /// <returns>A task.</returns>
    public Task ResetAsync()
        => Host.RestoreTenantAsync(_snapshot);

    /// <summary>
    /// Reads the state the company is in now.
    /// </summary>
    /// <returns>The state.</returns>
    public Task<CompanyState> ReadStateAsync()
        => OfficeStateReader.ReadAsync(Host, Tenant, Options.Layers);

    /// <summary>
    /// Reads the calls of tools the audit trail has.
    /// </summary>
    /// <returns>The calls.</returns>
    public Task<IReadOnlyList<AuditedCall>> ReadAuditAsync()
        => Host.InTenantAsync(Tenant, AuditedCalls.ReadAsync);

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => Host.DisposeAsync();

    private static HashSet<string> ReadSecrets(ReferenceCompanyOptions options)
        =>
        [
            .. ReferenceTables.Load(options.Pack)["pay"]
                .SelectMany(row => new[] { row["taxId"], row["bankAccount"], row["bankAccountChange"]?.Split(':').Last() })
                .Where(secret => secret is not null),
        ];
}
