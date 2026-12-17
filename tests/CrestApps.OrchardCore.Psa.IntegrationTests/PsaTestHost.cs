using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Environment.Shell;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the PSA integration tests, listening on a loopback port. Each test asks it for fresh
/// tenants with the features it needs (<see cref="CreateTenantAsync"/>), so no test sees another's records, and runs
/// code inside a tenant with <see cref="InTenantAsync{T}"/>, as a background job of that tenant would. The tenants run
/// on SQLite, or on SQL Server when <see cref="PsaDatabase.SqlServerConnectionVariable"/> is set (see
/// <see cref="PsaDatabase"/>).
/// </summary>
/// <remarks>
/// A tenant is set up from the Psa setup recipe (<see cref="PsaConstants.RecipeName"/>), as a new PSA site would be, so it
/// has the service desk, service levels, stages, work roles, rate card and role templates; a test that needs a bare
/// tenant asks for the Blank recipe with <see cref="CreateTenantFromRecipeAsync"/>.
/// </remarks>
public sealed class PsaTestHost : IAsyncLifetime
{
    /// <summary>
    /// The user name of every tenant's administrator.
    /// </summary>
    public const string AdminUserName = "admin";

    /// <summary>
    /// The password of every tenant's administrator, the one every local test site uses.
    /// </summary>
    public const string AdminPassword = "Password1!";

    private WebApplication _application;
    private string _applicationDataPath;
    private string _sqlServerDatabase;
    private string _sqlServerConnectionString;

    /// <summary>
    /// Gets the host's shell host.
    /// </summary>
    public IShellHost ShellHost { get; private set; }

    /// <summary>
    /// Gets the address of the host, the Default tenant's address.
    /// </summary>
    public Uri BaseAddress { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _applicationDataPath = Path.Combine(Path.GetTempPath(), $"crestapps-psa-{Guid.NewGuid():N}");
        var webRootPath = Path.Combine(_applicationDataPath, "wwwroot");
        Directory.CreateDirectory(webRootPath);

        if (PsaDatabase.IsSqlServer)
        {
            await CreateSqlServerDatabaseAsync();
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(PsaTestHost).Assembly.FullName,
            ContentRootPath = _applicationDataPath,
            EnvironmentName = Environments.Development,
            WebRootPath = webRootPath,
        });

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["OrchardCore:OrchardCore_Documents:CheckConcurrency"] = bool.FalseString;
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddOrchardCms()
            // The accounting package of the accounting sync tests: present in every tenant, used only where chosen.
            .ConfigureServices(services => services.AddAccountingProvider<IntegrationAccountingProvider>());
        builder.Services.Configure<ShellOptions>(options => options.ShellsApplicationDataPath = _applicationDataPath);
        TurnOffBackgroundTasks(builder.Services);

        _application = builder.Build();
        _application.UseOrchardCore();
        await _application.StartAsync();

        ShellHost = _application.Services.GetRequiredService<IShellHost>();
        await ShellHost.InitializeAsync();

        var port = new Uri(_application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.First()).Port;
        BaseAddress = new Uri($"http://127.0.0.1:{port}/");
    }

    /// <summary>
    /// Returns the settings of a tenant, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    public ShellSettings GetSettings(string name)
        => ShellHost.TryGetSettings(name, out var settings) ? settings : null;

    /// <summary>
    /// The name of Orchard Core's Blank setup recipe.
    /// </summary>
    public const string BlankRecipeName = "Blank";

    /// <summary>
    /// Creates a tenant with a new name, sets it up from the Psa recipe with an administrator
    /// (<see cref="AdminUserName"/>, <see cref="AdminPassword"/>) and enables the features.
    /// </summary>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<PsaTenant> CreateTenantAsync(params string[] features)
        => CreateTenantFromRecipeAsync(PsaConstants.RecipeName, features);

    /// <summary>
    /// Creates a tenant with a new name, sets it up from a setup recipe with an administrator and enables the features.
    /// </summary>
    /// <param name="recipeName">The name of the setup recipe, such as <see cref="BlankRecipeName"/>.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public async Task<PsaTenant> CreateTenantFromRecipeAsync(string recipeName, params string[] features)
    {
        ArgumentException.ThrowIfNullOrEmpty(recipeName);
        ArgumentNullException.ThrowIfNull(features);

        var name = $"Psa{Guid.NewGuid():N}"[..15];

        using (var settings = _application.Services.GetRequiredService<IShellSettingsManager>().CreateDefaultSettings().AsUninitialized().AsDisposable())
        {
            settings.Name = name;
            settings.RequestUrlPrefix = name.ToLowerInvariant();
            settings["DatabaseProvider"] = PsaDatabase.Provider;
            settings["Secret"] = Guid.NewGuid().ToString();

            await ShellHost.UpdateShellSettingsAsync(settings);
        }

        return await SetupTenantFromRecipeAsync(name, recipeName, features);
    }

    /// <summary>
    /// Sets up an existing, uninitialized tenant from the Psa recipe with an administrator and enables the features.
    /// Use it for the Default tenant when a test drives the site at <see cref="BaseAddress"/>.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<PsaTenant> SetupTenantAsync(string name, params string[] features)
        => SetupTenantFromRecipeAsync(name, PsaConstants.RecipeName, features);

    /// <summary>
    /// Sets up an existing, uninitialized tenant from a setup recipe with an administrator and enables the features.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="recipeName">The name of the setup recipe, such as <see cref="BlankRecipeName"/>.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public async Task<PsaTenant> SetupTenantFromRecipeAsync(string name, string recipeName, params string[] features)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(recipeName);
        ArgumentNullException.ThrowIfNull(features);

        var settings = GetSettings(name) ?? throw new InvalidOperationException($"No tenant '{name}'.");
        var errors = new Dictionary<string, string>();

        await using (var scope = await ShellHost.GetScopeAsync(settings))
        {
            await scope.UsingAsync(async shellScope =>
            {
                var services = shellScope.ServiceProvider;
                var accessor = services.GetRequiredService<IHttpContextAccessor>();
                accessor.HttpContext = new DefaultHttpContext { RequestServices = services };

                try
                {
                    var setup = services.GetRequiredService<ISetupService>();
                    var recipe = (await setup.GetSetupRecipesAsync()).FirstOrDefault(candidate => candidate.Name == recipeName)
                        ?? throw new InvalidOperationException($"No setup recipe '{recipeName}'.");
                    var context = new SetupContext
                    {
                        ShellSettings = settings,
                        EnabledFeatures = [],
                        Errors = errors,
                        Recipe = recipe,
                        Properties =
                        {
                            [SetupConstants.SiteName] = name,
                            [SetupConstants.AdminUsername] = AdminUserName,
                            [SetupConstants.AdminEmail] = "admin@example.com",
                            [SetupConstants.AdminPassword] = AdminPassword,
                            [SetupConstants.DatabaseProvider] = PsaDatabase.Provider,
                        },
                    };

                    if (PsaDatabase.IsSqlServer)
                    {
                        // One database for the run; each tenant keeps its tables apart with its own prefix.
                        context.Properties[SetupConstants.DatabaseConnectionString] = _sqlServerConnectionString;
                        context.Properties[SetupConstants.DatabaseTablePrefix] = name;
                    }
                    else
                    {
                        context.Properties[SetupConstants.DatabaseName] = "OrchardCore.db";
                        context.Properties[SetupConstants.DatabaseTablePrefix] = string.Empty;
                    }

                    await setup.SetupAsync(context);
                }
                finally
                {
                    accessor.HttpContext = null;
                }
            });
        }

        Assert.True(errors.Count == 0, $"The tenant '{name}' could not be set up: {string.Join("; ", errors.Select(error => $"{error.Key}: {error.Value}"))}");

        var tenant = new PsaTenant(name, features);

        if (features.Length > 0)
        {
            await InTenantAsync(tenant, async services =>
            {
                var manager = services.GetRequiredService<IShellFeaturesManager>();
                var available = await manager.GetAvailableFeaturesAsync();
                var missing = features.Except(available.Select(feature => feature.Id), StringComparer.Ordinal).ToList();

                Assert.True(missing.Count == 0, $"These features do not exist: {string.Join(", ", missing)}.");

                await manager.EnableFeaturesAsync(available.Where(feature => features.Contains(feature.Id, StringComparer.Ordinal)), force: true);
            });
        }

        return tenant;
    }

    /// <summary>
    /// Runs an operation inside a tenant's scope, with an HTTP context, as a background job of that tenant would. The
    /// scope's YesSql session is committed when the operation ends.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="tenant">The tenant.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation's result.</returns>
    public async Task<T> InTenantAsync<T>(PsaTenant tenant, Func<IServiceProvider, Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(operation);

        var settings = GetSettings(tenant.Name) ?? throw new InvalidOperationException($"No tenant '{tenant.Name}'.");
        var result = default(T);

        await using var scope = await ShellHost.GetScopeAsync(settings);

        // The context exists before the scope activates the tenant and stays until its deferred tasks have run, as it
        // does for a request on a site: activating a tenant runs the migrations of features enabled since, and some of
        // them (Rate Limits) need a request.
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        try
        {
            await scope.UsingAsync(async shellScope =>
            {
                var services = shellScope.ServiceProvider;
                accessor.HttpContext.RequestServices = services;

                result = await operation(services);
            });
        }
        finally
        {
            accessor.HttpContext = null;
        }

        return result;
    }

    /// <summary>
    /// Runs an operation inside a tenant's scope, as <see cref="InTenantAsync{T}"/> does.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(PsaTenant tenant, Func<IServiceProvider, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return InTenantAsync<bool>(tenant, async services =>
        {
            await operation(services);

            return true;
        });
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_application is not null)
        {
            await _application.StopAsync();
            await _application.DisposeAsync();
        }

        Type.GetType("Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite")
            ?.GetMethod("ClearAllPools", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?.Invoke(null, null);

        if (_sqlServerDatabase is not null)
        {
            SqlConnection.ClearAllPools();
            await ExecuteOnServerAsync($"ALTER DATABASE [{_sqlServerDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_sqlServerDatabase}];");
        }

        for (var attempt = 0; attempt < 10 && Directory.Exists(_applicationDataPath); attempt++)
        {
            try
            {
                Directory.Delete(_applicationDataPath, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(200);
            }
        }
    }

    /// <summary>
    /// Takes away Orchard Core's background service, which runs every tenant's background tasks on their schedules: a
    /// task that fired in the middle of a test (Agreements Billing at 25 past each hour, Recurring Invoices every 30
    /// minutes...) would change the records the test asserts on. A test that needs a task runs it itself, in the
    /// tenant, with <c>new TheTask().DoWorkAsync(services, cancellationToken)</c> inside <see cref="InTenantAsync{T}"/>.
    /// </summary>
    /// <param name="services">The host's services.</param>
    private static void TurnOffBackgroundTasks(IServiceCollection services)
    {
        var backgroundService = services
            .Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "ModularBackgroundService")
            .ToList();

        // Fails loudly if Orchard Core renames or registers it otherwise, so the tests never run with it on by surprise.
        Assert.True(backgroundService.Count > 0, "Orchard Core's ModularBackgroundService was not found among the host's services.");

        foreach (var descriptor in backgroundService)
        {
            services.Remove(descriptor);
        }
    }

    private async Task CreateSqlServerDatabaseAsync()
    {
        _sqlServerDatabase = $"psa_tests_{Guid.NewGuid():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE [{_sqlServerDatabase}];");

        _sqlServerConnectionString = new SqlConnectionStringBuilder(PsaDatabase.SqlServerConnectionString)
        {
            InitialCatalog = _sqlServerDatabase,
        }.ConnectionString;
    }

    private static async Task ExecuteOnServerAsync(string sql)
    {
        var builder = new SqlConnectionStringBuilder(PsaDatabase.SqlServerConnectionString)
        {
            InitialCatalog = "master",
        };

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();

        // The database name is made here from a GUID, never from input.
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }
}
