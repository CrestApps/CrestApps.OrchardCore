using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Agreements suite (<see cref="OrchardTestHost"/>). Each test sets up a tenant of its
/// own from the Blank recipe with the features it needs, so its records are its own. Background tasks are off: a test
/// runs the steps and tasks it needs.
/// </summary>
public sealed class AgreementsTestHost : IAsyncLifetime
{
    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(AgreementsTestHost).Assembly,
            Name = "agreements",
            RunBackgroundTasks = false,
        };

        options.Configuration["OrchardCore:OrchardCore_Documents:CheckConcurrency"] = bool.FalseString;

        Host = await OrchardTestHost.StartAsync(options);
    }

    /// <summary>
    /// Creates a tenant with a new name, set up from the Blank recipe with the administrator of <see cref="TestSiteLogin"/>,
    /// with the features.
    /// </summary>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<TestTenant> CreateTenantAsync(params string[] features)
        => Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, features);

    /// <summary>
    /// Runs an operation inside a tenant's scope; the scope's session is committed when it ends.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="tenant">The tenant.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation's result.</returns>
    public Task<T> InTenantAsync<T>(TestTenant tenant, Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(tenant.Name, operation);

    /// <summary>
    /// Runs an operation inside a tenant's scope; the scope's session is committed when it ends.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(TestTenant tenant, Func<IServiceProvider, Task> operation)
        => Host.InTenantAsync(tenant.Name, operation);

    /// <summary>
    /// Creates an HTTP client of a tenant signed in as its administrator, which does not follow redirects.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The client.</returns>
    public Task<HttpClient> CreateAdminClientAsync(TestTenant tenant)
        => Host.CreateClientAsync(tenant.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}

/// <summary>
/// Shares one host between the Agreements test classes.
/// </summary>
[CollectionDefinition(Name)]
public sealed class AgreementsCollection : ICollectionFixture<AgreementsTestHost>
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "Agreements host";
}
