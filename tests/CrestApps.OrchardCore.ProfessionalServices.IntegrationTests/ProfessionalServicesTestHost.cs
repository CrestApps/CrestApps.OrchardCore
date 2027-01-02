using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Extensions;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the professional services suites (<see cref="OrchardTestHost"/>). Each test asks it for fresh tenants with
/// the features it needs (<see cref="CreateTenantAsync"/>), so no test sees another's records, and runs code inside a
/// tenant with <see cref="InTenantAsync{T}"/>. Background tasks are off: one that fired in the middle of a test would
/// change the records the test asserts on, so a test that needs a task runs it itself, in the tenant, with
/// <c>new TheTask().DoWorkAsync(services, cancellationToken)</c>.
/// </summary>
/// <remarks>
/// A tenant is set up from the Professional Services setup recipe (<see cref="ProfessionalServicesConstants.RecipeName"/>), as a new professional services site would be, so it
/// has the service desk, service levels, stages, work roles, rate card and role templates; a test that needs a bare
/// tenant asks for <see cref="OrchardTestHost.BlankRecipe"/> with <see cref="CreateTenantFromRecipeAsync"/>.
/// </remarks>
public sealed class ProfessionalServicesTestHost : IAsyncLifetime
{
    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets the host's shell host.
    /// </summary>
    public IShellHost ShellHost => Host.ShellHost;

    /// <summary>
    /// Gets the address of the host, the Default tenant's address.
    /// </summary>
    public Uri BaseAddress => Host.BaseAddress;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
        => Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ProfessionalServicesTestHost).Assembly,
            Name = "services",
            RunBackgroundTasks = false,

            // The accounting package of the accounting sync tests: present in every tenant, used only where chosen.
            // A phone provider's credentials that only remember who they were taken from, and calls that a test sets.
            ConfigureOrchard = builder => builder.ConfigureServices(services => services
                .AddAccountingProvider<IntegrationAccountingProvider>()
                .AddSingleton<ISoftPhoneCredentialRevoker, RecordingCredentialRevoker>()
                .AddTelephonyProvider<TestPhoneProvider>(TestPhoneProvider.ProviderName)),
        });

    /// <summary>
    /// Returns the settings of a tenant, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <returns>The settings.</returns>
    public ShellSettings GetSettings(string name)
        => Host.GetSettings(name);

    /// <summary>
    /// Creates a tenant with a new name, set up from the Professional Services recipe with the administrator of <see cref="TestSiteLogin"/>,
    /// with the features.
    /// </summary>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<TestTenant> CreateTenantAsync(params string[] features)
        => Host.CreateTenantAsync(ProfessionalServicesConstants.RecipeName, features);

    /// <summary>
    /// Creates a tenant with a new name, set up from a setup recipe with the administrator of <see cref="TestSiteLogin"/>,
    /// with the features.
    /// </summary>
    /// <param name="recipeName">The name of the setup recipe, such as <see cref="OrchardTestHost.BlankRecipe"/>.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<TestTenant> CreateTenantFromRecipeAsync(string recipeName, params string[] features)
        => Host.CreateTenantAsync(recipeName, features);

    /// <summary>
    /// Sets up an existing, uninitialized tenant from the Professional Services recipe with the administrator of <see cref="TestSiteLogin"/>,
    /// with the features. Use it for the Default tenant when a test drives the site at <see cref="BaseAddress"/>.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<TestTenant> SetupTenantAsync(string name, params string[] features)
        => Host.SetupTenantAsync(name, ProfessionalServicesConstants.RecipeName, features);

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
    /// Creates an HTTP client of a tenant, signed in with the password of <see cref="TestSiteLogin"/>, which does not
    /// follow redirects. A user who has set up two-factor sign-in can't sign in with it.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="userName">The user, by default the administrator.</param>
    /// <returns>The client.</returns>
    public Task<HttpClient> CreateClientAsync(TestTenant tenant, string userName = TestSiteLogin.UserName)
        => Host.CreateClientAsync(tenant.BaseAddress, userName, cancellationToken: TestContext.Current.CancellationToken);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}
