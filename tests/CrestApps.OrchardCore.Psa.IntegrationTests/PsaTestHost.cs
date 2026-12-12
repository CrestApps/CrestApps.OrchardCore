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
/// The Psa setup recipe comes with WP03; until then a tenant is set up blank and given the features a test names.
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
        builder.Services.AddOrchardCms();
        builder.Services.Configure<ShellOptions>(options => options.ShellsApplicationDataPath = _applicationDataPath);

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
    /// Creates a tenant with a new name, sets it up blank with an administrator (<see cref="AdminUserName"/>,
    /// <see cref="AdminPassword"/>) and enables the features.
    /// </summary>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public async Task<PsaTenant> CreateTenantAsync(params string[] features)
    {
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

        return await SetupTenantAsync(name, features);
    }

    /// <summary>
    /// Sets up an existing, uninitialized tenant blank with an administrator and enables the features. Use it for the
    /// Default tenant when a test drives the site at <see cref="BaseAddress"/>.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public async Task<PsaTenant> SetupTenantAsync(string name, params string[] features)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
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
                    var recipe = (await setup.GetSetupRecipesAsync()).First(candidate => candidate.Name == "Blank");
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
        await scope.UsingAsync(async shellScope =>
        {
            var services = shellScope.ServiceProvider;
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = new DefaultHttpContext { RequestServices = services };

            try
            {
                result = await operation(services);
            }
            finally
            {
                accessor.HttpContext = null;
            }
        });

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
