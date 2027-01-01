using CrestApps.OrchardCore.ReferenceCompany.Layers;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// Harbor &amp; Pine Supply: one invented company whose records, dates and answers are known, for any test that needs a real
/// office to work in.
/// </summary>
public static class ReferenceCompany
{
    private static readonly ReferenceLayer[] _layers =
    [
        new CoreLayer(),
        new SalesLayer(),
        new MoneyLayer(),
        new PeopleLayer(),
        new ServiceLayer(),
        new CrmLayer(),
        new LearningLayer(),
    ];

    /// <summary>
    /// Sets the company up in a tenant: enables the features of its layers, writes their records, and sets the clock to the
    /// company's moment. The host needs a clock (<see cref="OrchardTestHostOptions.Clock"/>), and should have an outbound
    /// recorder, or the site sends what it has to say about the records.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="tenantName">A tenant that was set up from the Blank recipe.</param>
    /// <param name="options">What to set up, or <see langword="null"/> for every layer of the public pack.</param>
    /// <returns>A task.</returns>
    public static async Task SeedAsync(OrchardTestHost host, string tenantName, ReferenceCompanyOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrEmpty(tenantName);

        if (host.Clock is null)
        {
            throw new InvalidOperationException("The reference company needs a host with a clock: set OrchardTestHostOptions.Clock.");
        }

        options ??= new ReferenceCompanyOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Moment, ReferenceCompanyOptions.DefaultMoment, nameof(options));

        var layers = Select(options.Layers);
        var context = new ReferenceSeedContext(host, tenantName, ReferenceTables.Load(options.Pack), options);

        // What the site has to say about records of the past is no one's message.
        await (host.Outbound?.IgnoreAsync(() => SeedLayersAsync(context, layers)) ?? SeedLayersAsync(context, layers));
    }

    private static async Task SeedLayersAsync(ReferenceSeedContext context, IReadOnlyList<ReferenceLayer> layers)
    {
        var clock = context.Host.Clock;
        var stood = clock.Stands;

        // Nothing that is written may depend on how fast the machine is.
        clock.Stop();

        try
        {
            context.MoveTo(context.Options.Moment);

            await context.Host.EnableFeaturesAsync(context.TenantName, [.. layers.SelectMany(layer => layer.Features).Distinct(StringComparer.Ordinal)]);

            foreach (var layer in layers)
            {
                await layer.SeedAsync(context);
            }
        }
        finally
        {
            context.MoveTo(context.Options.Moment);

            if (!stood)
            {
                clock.Run();
            }
        }
    }

    /// <summary>
    /// Reads the business state of a company.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="tenantName">The tenant.</param>
    /// <param name="layers">The layers to read, with the ones they need. Empty means every layer.</param>
    /// <returns>The state.</returns>
    public static Task<CompanyState> ReadStateAsync(OrchardTestHost host, string tenantName, params string[] layers)
    {
        ArgumentNullException.ThrowIfNull(host);

        return host.InTenantAsync(tenantName, async services =>
        {
            var state = new CompanyState();

            foreach (var layer in Select(layers))
            {
                await layer.ReadStateAsync(services, state);
            }

            return state;
        });
    }

    private static List<ReferenceLayer> Select(IReadOnlyList<string> names)
    {
        if (names is null || names.Count == 0)
        {
            return [.. _layers];
        }

        var selected = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in names)
        {
            Add(name);
        }

        // In the order of the list above, which puts a layer after the ones it needs.
        return [.. _layers.Where(layer => selected.Contains(layer.Name))];

        void Add(string name)
        {
            var layer = _layers.FirstOrDefault(candidate => candidate.Name == name)
                ?? throw new ArgumentException($"The reference company has no layer '{name}'.", nameof(names));

            if (selected.Add(name))
            {
                foreach (var required in layer.Requires)
                {
                    Add(required);
                }
            }
        }
    }
}
