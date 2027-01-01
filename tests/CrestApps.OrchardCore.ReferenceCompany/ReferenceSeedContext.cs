using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What a layer writes its records with.
/// </summary>
public sealed class ReferenceSeedContext
{
    internal ReferenceSeedContext(OrchardTestHost host, string tenantName, ReferenceTables tables, ReferenceCompanyOptions options)
    {
        Host = host;
        TenantName = tenantName;
        Tables = tables;
        Options = options;
    }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; }

    /// <summary>
    /// Gets the name of the tenant.
    /// </summary>
    public string TenantName { get; }

    /// <summary>
    /// Gets the source tables.
    /// </summary>
    public ReferenceTables Tables { get; }

    /// <summary>
    /// Gets the options.
    /// </summary>
    public ReferenceCompanyOptions Options { get; }

    /// <summary>
    /// Runs recipe steps in the site.
    /// </summary>
    /// <param name="steps">The steps.</param>
    /// <returns>A task.</returns>
    public Task RunStepsAsync(params JsonObject[] steps)
        => Host.RunRecipeAsync(TenantName, new JsonObject
        {
            ["name"] = "ReferenceCompany",
            ["steps"] = new JsonArray([.. steps]),
        });

    /// <summary>
    /// Runs an operation in the site, in a request of its own.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => Host.InTenantAsync(TenantName, operation);

    /// <summary>
    /// Runs an operation in the site, in a request of its own.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(TenantName, operation);

    /// <summary>
    /// Sets the site's clock to a local time of the company, so what is written next happened then. The clock is put back to
    /// the company's moment after the last layer.
    /// </summary>
    /// <param name="localTime">The local time.</param>
    public void MoveTo(DateTime localTime)
        => Host.Clock.MoveTo(ToUtc(localTime));

    /// <summary>
    /// Converts a local time of the company to UTC.
    /// </summary>
    /// <param name="localTime">The local time.</param>
    /// <returns>The moment, in UTC.</returns>
    public static DateTime ToUtc(DateTime localTime)
        => SimulationClock.ToUtc(localTime, ReferenceCompanyOptions.TimeZone);

    /// <summary>
    /// Makes a JSON array.
    /// </summary>
    /// <param name="nodes">The items.</param>
    /// <returns>The array.</returns>
    public static JsonArray Array(IEnumerable<JsonNode> nodes)
        => new([.. nodes]);
}
