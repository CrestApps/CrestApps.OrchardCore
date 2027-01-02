using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Environment.Shell;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Setup.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// One real Orchard Core host for a test suite, listening on a loopback port. A suite sets tenants up from a setup recipe
/// with the features it needs (<see cref="SetupTenantAsync"/>, <see cref="CreateTenantAsync"/>), runs code inside a tenant
/// as a background job of that tenant would (<see cref="InTenantAsync{T}(string, Func{IServiceProvider, Task{T}})"/>),
/// runs recipes given as JSON, creates users, and drives pages with a cookie HTTP client
/// (<see cref="CreateClientAsync"/>) or a browser. Tenants run on SQLite, or on SQL Server when
/// <see cref="TestDatabase.SqlServerConnectionVariable"/> is set.
/// </summary>
public sealed partial class OrchardTestHost : IAsyncDisposable
{
    /// <summary>
    /// The name of Orchard Core's Blank setup recipe.
    /// </summary>
    public const string BlankRecipe = "Blank";

    private readonly WebApplication _application;
    private readonly string _applicationDataPath;
    private readonly string _siteTimeZone;
    private string _sqlServerDatabase;
    private string _sqlServerConnectionString;

    private OrchardTestHost(WebApplication application, string applicationDataPath, string siteTimeZone)
    {
        _application = application;
        _siteTimeZone = siteTimeZone;
        _applicationDataPath = applicationDataPath;
    }

    /// <summary>
    /// Gets the host's services, outside any tenant.
    /// </summary>
    public IServiceProvider Services => _application.Services;

    /// <summary>
    /// Gets the host's shell host.
    /// </summary>
    public IShellHost ShellHost => _application.Services.GetRequiredService<IShellHost>();

    /// <summary>
    /// Gets the host's address, which is the Default tenant's address.
    /// </summary>
    public Uri BaseAddress { get; private set; }

    /// <summary>
    /// Gets the host's temporary content root, which holds <c>App_Data</c> and <c>wwwroot</c>.
    /// </summary>
    public string ContentRootPath => _applicationDataPath;

    /// <summary>
    /// Builds and starts a host.
    /// </summary>
    /// <param name="options">How to build the host, or <see langword="null"/> for the defaults.</param>
    /// <returns>The started host.</returns>
    public static async Task<OrchardTestHost> StartAsync(OrchardTestHostOptions options = null)
    {
        options ??= new OrchardTestHostOptions();

        var applicationDataPath = Path.Combine(Path.GetTempPath(), $"crestapps-{options.Name}-{Guid.NewGuid():N}");
        var webRootPath = Path.Combine(applicationDataPath, "wwwroot");
        Directory.CreateDirectory(webRootPath);

        var applicationAssembly = options.ApplicationAssembly
            ?? Assembly.GetEntryAssembly()
            ?? throw new InvalidOperationException("Set OrchardTestHostOptions.ApplicationAssembly: there is no entry assembly.");

        WebApplication application;

        try
        {
            application = Build(options, applicationAssembly, applicationDataPath, webRootPath);
        }
        catch
        {
            // Nothing else owns the folder yet.
            await DeleteFolderAsync(applicationDataPath);

            throw;
        }

        var host = new OrchardTestHost(application, applicationDataPath, options.SiteTimeZone);

        try
        {
            if (TestDatabase.IsSqlServer)
            {
                await host.CreateSqlServerDatabaseAsync();
            }

            await application.StartAsync();
            await host.ShellHost.InitializeAsync();

            var address = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.First();
            host.BaseAddress = new Uri($"http://127.0.0.1:{new Uri(address).Port}/");
        }
        catch
        {
            await host.DisposeAsync();

            throw;
        }

        return host;
    }

    private static WebApplication Build(OrchardTestHostOptions options, Assembly applicationAssembly, string applicationDataPath, string webRootPath)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = applicationAssembly.FullName,
            ContentRootPath = applicationDataPath,
            EnvironmentName = options.EnvironmentName,
            WebRootPath = webRootPath,
        });

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        // Tests write the same documents from several scopes in a row; Orchard Core's document concurrency check would turn
        // that into failures no real site sees.
        builder.Configuration["OrchardCore:OrchardCore_Documents:CheckConcurrency"] = bool.FalseString;

        // A pooled SQLite connection remembers the tables it saw when it was last used. One from before a feature's tables
        // were created reports "no such table" when it is used again while another connection writes, instead of waiting,
        // because SQLite cannot read the new list of tables from a locked file. A new connection waits for the lock.
        builder.Configuration["OrchardCore:OrchardCore_Data_Sqlite:UseConnectionPooling"] = bool.FalseString;

        foreach (var entry in options.Configuration)
        {
            builder.Configuration[entry.Key] = entry.Value;
        }

        var orchardCore = builder.Services.AddOrchardCms();
        options.ConfigureOrchard?.Invoke(orchardCore);
        options.ConfigureServices?.Invoke(builder.Services);
        builder.Services.Configure<ShellOptions>(shellOptions => shellOptions.ShellsApplicationDataPath = applicationDataPath);

        if (!options.RunBackgroundTasks)
        {
            TurnOffBackgroundTasks(builder.Services);
        }

        var application = builder.Build();

        try
        {
            options.ConfigurePipeline?.Invoke(application);
            application.UseOrchardCore();
        }
        catch
        {
            ((IDisposable)application).Dispose();

            throw;
        }

        return application;
    }

    /// <summary>
    /// Returns the settings of a tenant, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <returns>The settings.</returns>
    public ShellSettings GetSettings(string name)
        => ShellHost.TryGetSettings(name, out var settings) ? settings : null;

    /// <summary>
    /// Adds an uninitialized tenant, ready for <see cref="SetupTenantAsync"/>.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="requestUrlPrefix">The tenant's URL prefix, or <see langword="null"/> when it is reached by host.</param>
    /// <param name="requestUrlHost">The tenant's host name, or <see langword="null"/> when it is reached by prefix.</param>
    /// <returns>The tenant's settings.</returns>
    public async Task<ShellSettings> AddTenantAsync(string name, string requestUrlPrefix, string requestUrlHost = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using (var settings = _application.Services.GetRequiredService<IShellSettingsManager>().CreateDefaultSettings().AsUninitialized().AsDisposable())
        {
            settings.Name = name;
            settings.RequestUrlPrefix = requestUrlPrefix;
            settings.RequestUrlHost = requestUrlHost;
            settings["DatabaseProvider"] = TestDatabase.Provider;
            settings["Secret"] = Guid.NewGuid().ToString();

            await ShellHost.UpdateShellSettingsAsync(settings);
        }

        return GetSettings(name);
    }

    /// <summary>
    /// Adds a tenant with a new name and a URL prefix equal to it, sets it up from a setup recipe with the administrator
    /// in <see cref="TestSiteLogin"/>, and enables the features. Each test that calls it gets records no other test sees.
    /// </summary>
    /// <param name="recipeName">The setup recipe, such as <see cref="BlankRecipe"/>.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public async Task<TestTenant> CreateTenantAsync(string recipeName, params string[] features)
    {
        var name = $"T{Guid.NewGuid():N}"[..15];

        await AddTenantAsync(name, name.ToLowerInvariant());

        return await SetupTenantAsync(name, recipeName, features);
    }

    /// <summary>
    /// Sets up an uninitialized tenant, such as the Default tenant, from a setup recipe with the administrator in
    /// <see cref="TestSiteLogin"/>, and enables the features.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="recipeName">The setup recipe, such as <see cref="BlankRecipe"/>.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public Task<TestTenant> SetupTenantAsync(string name, string recipeName, params string[] features)
        => SetupTenantAsync(name, recipeName, TestAdministrator.Default, features);

    /// <summary>
    /// Sets up an uninitialized tenant from a setup recipe with an administrator of the test's choosing, and enables the
    /// features.
    /// </summary>
    /// <param name="name">The tenant name.</param>
    /// <param name="recipeName">The setup recipe, such as <see cref="BlankRecipe"/>.</param>
    /// <param name="administrator">The administrator. It has a type of its own, so that feature ids can never be taken
    /// for a user name and a password.</param>
    /// <param name="features">The ids of the features to enable; their dependencies come along.</param>
    /// <returns>The tenant.</returns>
    public async Task<TestTenant> SetupTenantAsync(string name, string recipeName, TestAdministrator administrator, params string[] features)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(recipeName);
        ArgumentNullException.ThrowIfNull(administrator);
        ArgumentException.ThrowIfNullOrEmpty(administrator.UserName, nameof(administrator));
        ArgumentException.ThrowIfNullOrEmpty(administrator.Password, nameof(administrator));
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
                    var recipes = await setup.GetSetupRecipesAsync();
                    var recipe = recipes.FirstOrDefault(candidate => candidate.Name == recipeName)
                        ?? throw new InvalidOperationException($"No setup recipe '{recipeName}'. Available: {string.Join(", ", recipes.Select(candidate => candidate.Name))}.");

                    var context = new SetupContext
                    {
                        ShellSettings = settings,
                        EnabledFeatures = [],
                        Errors = errors,
                        Recipe = recipe,
                        Properties =
                        {
                            [SetupConstants.SiteName] = name,
                            [SetupConstants.AdminUsername] = administrator.UserName,
                            [SetupConstants.AdminEmail] = administrator.Email,
                            [SetupConstants.AdminPassword] = administrator.Password,
                            [SetupConstants.DatabaseProvider] = TestDatabase.Provider,
                        },
                    };

                    if (_siteTimeZone is not null)
                    {
                        context.Properties[SetupConstants.SiteTimeZone] = _siteTimeZone;
                    }

                    if (TestDatabase.IsSqlServer)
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

        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"The tenant '{name}' could not be set up: {string.Join("; ", errors.Select(error => $"{error.Key}: {error.Value}"))}");
        }

        if (features.Length > 0)
        {
            await EnableFeaturesAsync(name, features);
        }

        return new TestTenant(name, GetTenantAddress(GetSettings(name)));
    }

    /// <summary>
    /// Makes a tenant lose its data protection keys, as a move or a restore without them does: what it protected can't be read
    /// any more, sign-in cookies included, and it makes new keys. The tenant is restarted.
    /// </summary>
    /// <param name="tenantName">The tenant.</param>
    public async Task LoseDataProtectionKeysAsync(string tenantName)
    {
        var keys = Path.Combine(ContentRootPath, "Sites", tenantName, "DataProtection-Keys");

        foreach (var key in Directory.GetFiles(keys, "*.xml"))
        {
            File.Delete(key);
        }

        await ShellHost.ReloadShellContextAsync(GetSettings(tenantName));
    }

    /// <summary>
    /// Changes a tenant's own configuration, as an entry in its <c>appsettings.json</c> does, and restarts it with it.
    /// </summary>
    /// <param name="tenantName">The tenant.</param>
    /// <param name="values">The values, by key, such as <c>CrestApps_Workforce:WebPush:MaxSubscriptionsPerWorker</c>.</param>
    public async Task ConfigureTenantAsync(string tenantName, params (string Key, string Value)[] values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var settings = GetSettings(tenantName);

        foreach (var (key, value) in values)
        {
            settings[key] = value;
        }

        await ShellHost.UpdateShellSettingsAsync(settings);
    }

    /// <summary>
    /// Enables features in a tenant, with their dependencies. Fails when a feature does not exist.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="features">The ids of the features.</param>
    /// <returns>A task.</returns>
    public Task EnableFeaturesAsync(string tenantName, params string[] features)
    {
        ArgumentNullException.ThrowIfNull(features);

        return InTenantAsync(tenantName, async services =>
        {
            var manager = services.GetRequiredService<IShellFeaturesManager>();
            var available = await manager.GetAvailableFeaturesAsync();
            var missing = features.Except(available.Select(feature => feature.Id), StringComparer.Ordinal).ToList();

            if (missing.Count > 0)
            {
                throw new InvalidOperationException($"These features do not exist: {string.Join(", ", missing)}.");
            }

            await manager.EnableFeaturesAsync(available.Where(feature => features.Contains(feature.Id, StringComparer.Ordinal)), force: true);
        });
    }

    /// <summary>
    /// Runs an operation inside a tenant's scope, with an HTTP context, as a background job of that tenant would. The
    /// scope's YesSql session is committed when the operation ends.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation's result.</returns>
    public async Task<T> InTenantAsync<T>(string tenantName, Func<IServiceProvider, Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var settings = GetSettings(tenantName) ?? throw new InvalidOperationException($"No tenant '{tenantName}'.");
        var result = default(T);

        await using var scope = await ShellHost.GetScopeAsync(settings);

        // The context exists before the scope activates the tenant and stays until its deferred tasks have run, as it does
        // for a request on a site: activating a tenant runs the migrations of features enabled since, and some need a request.
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        try
        {
            await scope.UsingAsync(async shellScope =>
            {
                accessor.HttpContext.RequestServices = shellScope.ServiceProvider;

                result = await operation(shellScope.ServiceProvider);
            });
        }
        finally
        {
            accessor.HttpContext = null;
        }

        return result;
    }

    /// <summary>
    /// Runs an operation inside a tenant's scope, as <see cref="InTenantAsync{T}(string, Func{IServiceProvider, Task{T}})"/> does.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(string tenantName, Func<IServiceProvider, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return InTenantAsync<bool>(tenantName, async services =>
        {
            await operation(services);

            return true;
        });
    }

    /// <summary>
    /// Runs a recipe given as JSON in a tenant.
    /// </summary>
    /// <param name="tenantName">The tenant name.</param>
    /// <param name="recipe">The recipe, with a <c>name</c> and its <c>steps</c>.</param>
    /// <returns>A task.</returns>
    public Task RunRecipeAsync(string tenantName, JsonObject recipe)
        => InTenantAsync(tenantName, services => RunRecipeAsync(services, recipe));

    /// <summary>
    /// Runs a recipe given as JSON with a tenant's services.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="recipe">The recipe, with a <c>name</c> and its <c>steps</c>.</param>
    /// <returns>A task.</returns>
    public static async Task RunRecipeAsync(IServiceProvider services, JsonObject recipe)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(recipe);

        var folder = Path.Combine(Path.GetTempPath(), $"crestapps-recipe-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "Recipe.json"), recipe.ToJsonString(), Encoding.UTF8);

            using var fileProvider = new PhysicalFileProvider(folder);
            var descriptor = new RecipeDescriptor
            {
                Name = recipe["name"]?.GetValue<string>() ?? "Recipe",
                FileProvider = fileProvider,
                BasePath = string.Empty,
                RecipeFileInfo = fileProvider.GetFileInfo("Recipe.json"),
            };

            await services.GetRequiredService<IRecipeExecutor>().ExecuteAsync(Guid.NewGuid().ToString("n"), descriptor, new Dictionary<string, object>(), CancellationToken.None);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Runs a recipe the tenant's enabled features ship, such as a sample's recipe, found by its name.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="name">The recipe's name.</param>
    /// <returns>A task.</returns>
    public static async Task RunHarvestedRecipeAsync(IServiceProvider services, string name)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        var recipes = new List<RecipeDescriptor>();

        foreach (var harvester in services.GetServices<IRecipeHarvester>())
        {
            recipes.AddRange(await harvester.HarvestRecipesAsync());
        }

        var recipe = recipes.FirstOrDefault(candidate => candidate.Name == name)
            ?? throw new InvalidOperationException($"No recipe '{name}'.");

        await services.GetRequiredService<IRecipeExecutor>().ExecuteAsync(Guid.NewGuid().ToString("n"), recipe, new Dictionary<string, object>(), CancellationToken.None);
    }

    /// <summary>
    /// Creates an enabled user with a confirmed e-mail address and the password in <see cref="TestSiteLogin"/>.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="userName">The user name; the e-mail address is the user name at example.com.</param>
    /// <param name="roles">The user's roles.</param>
    /// <returns>The user's id.</returns>
    public static async Task<string> CreateUserAsync(IServiceProvider services, string userName, params string[] roles)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(userName);

        var errors = new List<string>();
        var user = await services.GetRequiredService<IUserService>().CreateUserAsync(new User
        {
            UserName = userName,
            Email = userName + "@example.com",
            EmailConfirmed = true,
            IsEnabled = true,
            RoleNames = [.. roles],
        }, TestSiteLogin.Password, (_, message) => errors.Add(message));

        return user is User created
            ? created.UserId
            : throw new InvalidOperationException($"The user '{userName}' could not be created: {string.Join(", ", errors)}");
    }

    /// <summary>
    /// Creates the sign-in cookie of a user's session as the session policy stamps it, so a test can use a session that
    /// started or was last used some time ago without waiting.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="userName">The user name.</param>
    /// <param name="signedIn">When the person signed in, or <see langword="null"/> for a cookie without the stamp.</param>
    /// <param name="lastSeen">When the session was last used, or <see langword="null"/> for a cookie without the stamp.</param>
    /// <param name="issuedUtc">When the cookie was issued; by default when the session was last used.</param>
    /// <returns>The cookie's name, and its parts as <c>name=value</c>: a large cookie is split as the site splits it.</returns>
    public static async Task<(string Name, IReadOnlyList<string> Cookies)> CreateSessionCookieAsync(
        IServiceProvider services,
        string userName,
        DateTimeOffset? signedIn,
        DateTimeOffset? lastSeen,
        DateTimeOffset? issuedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(userName);

        var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
        var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
        var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var issued = issuedUtc ?? lastSeen ?? DateTimeOffset.UtcNow;
        var properties = new AuthenticationProperties
        {
            IssuedUtc = issued,
            ExpiresUtc = issued.AddDays(14),
        };

        if (signedIn is { } signedInUtc)
        {
            properties.Items[".crestapps.signedIn"] = signedInUtc.ToString("O", CultureInfo.InvariantCulture);
        }

        if (lastSeen is { } lastSeenUtc)
        {
            properties.Items[".crestapps.lastSeen"] = lastSeenUtc.ToString("O", CultureInfo.InvariantCulture);
        }

        var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, properties, IdentityConstants.ApplicationScheme));
        var context = new DefaultHttpContext();
        options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

        return (options.Cookie.Name, [.. context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0])]);
    }

    /// <summary>
    /// Creates an HTTP client with cookies that does not follow redirects, signed in when a user name is given.
    /// </summary>
    /// <param name="baseAddress">The site or tenant address, or <see langword="null"/> for the Default tenant.</param>
    /// <param name="userName">The user to sign in, or <see langword="null"/> for an anonymous client.</param>
    /// <param name="password">The user's password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The client.</returns>
    public async Task<HttpClient> CreateClientAsync(Uri baseAddress = null, string userName = null, string password = TestSiteLogin.Password, CancellationToken cancellationToken = default)
    {
        var http = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false })
        {
            BaseAddress = baseAddress ?? BaseAddress,
        };

        if (userName is not null)
        {
            var login = await http.GetStringAsync("Login", cancellationToken);
            using var signedIn = await http.PostAsync("Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["LoginForm.UserName"] = userName,
                ["LoginForm.Password"] = password,
                ["__RequestVerificationToken"] = AntiforgeryToken(login),
            }), cancellationToken);

            if (signedIn.StatusCode != HttpStatusCode.Redirect)
            {
                http.Dispose();

                throw new InvalidOperationException($"'{userName}' could not sign in: the login page answered {(int)signedIn.StatusCode}.");
            }
        }

        return http;
    }

    /// <summary>
    /// Reads the antiforgery token of a page's first form.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <returns>The token.</returns>
    public static string AntiforgeryToken(string html)
        => html is not null && AntiforgeryTokenPattern().Match(html) is { Success: true } match
            ? WebUtility.HtmlDecode(match.Groups["token"].Value)
            : throw new InvalidOperationException("The page has no antiforgery token.");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _application.StopAsync();
        }
        catch (InvalidOperationException)
        {
            // The host never started.
        }

        await _application.DisposeAsync();

        // Microsoft.Data.Sqlite pools its connections, and a pooled connection keeps the database file open after the host
        // is gone; on Windows that blocks deleting the folder. It is only a dependency of the CMS targets, so it is reached
        // by name.
        Type.GetType("Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite")
            ?.GetMethod("ClearAllPools", BindingFlags.Public | BindingFlags.Static)
            ?.Invoke(null, null);

        if (_sqlServerDatabase is not null)
        {
            SqlConnection.ClearAllPools();

            try
            {
                await ExecuteOnServerAsync($"ALTER DATABASE [{_sqlServerDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_sqlServerDatabase}];");
            }
            catch (SqlException)
            {
                // Disposing runs after a failure too; it must not hide that failure. The database is left behind.
            }
        }

        await DeleteFolderAsync(_applicationDataPath);
    }

    private static async Task DeleteFolderAsync(string path)
    {
        // The system can take a moment to release a file after its handle closes.
        for (var attempt = 0; attempt < 10 && Directory.Exists(path); attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(200);
            }
        }
    }

    private Uri GetTenantAddress(ShellSettings settings)
    {
        var address = BaseAddress;

        if (!string.IsNullOrEmpty(settings.RequestUrlHost))
        {
            // A host may carry a port or start with a wildcard; the test host answers on its own port for any name.
            var host = settings.RequestUrlHosts.First().Split(':')[0];

            if (host.StartsWith("*.", StringComparison.Ordinal))
            {
                host = "tenant" + host[1..];
            }

            address = new UriBuilder(address) { Host = host }.Uri;
        }

        return string.IsNullOrEmpty(settings.RequestUrlPrefix) ? address : new Uri(address, settings.RequestUrlPrefix.Trim('/') + "/");
    }

    /// <summary>
    /// Takes away Orchard Core's background service, which runs every tenant's background tasks on their schedules.
    /// </summary>
    /// <param name="services">The host's services.</param>
    private static void TurnOffBackgroundTasks(IServiceCollection services)
    {
        var backgroundService = services
            .Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "ModularBackgroundService")
            .ToList();

        // Fails loudly if Orchard Core renames or registers it otherwise, so a suite never runs with it on by surprise.
        if (backgroundService.Count == 0)
        {
            throw new InvalidOperationException("Orchard Core's ModularBackgroundService was not found among the host's services.");
        }

        foreach (var descriptor in backgroundService)
        {
            services.Remove(descriptor);
        }
    }

    private async Task CreateSqlServerDatabaseAsync()
    {
        var database = $"crestapps_tests_{Guid.NewGuid():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE [{database}];");

        // Only a database that exists is dropped when the host is disposed.
        _sqlServerDatabase = database;
        _sqlServerConnectionString = new SqlConnectionStringBuilder(TestDatabase.SqlServerConnectionString)
        {
            InitialCatalog = database,
        }.ConnectionString;
    }

    private static async Task ExecuteOnServerAsync(string sql)
    {
        var builder = new SqlConnectionStringBuilder(TestDatabase.SqlServerConnectionString)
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

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"(?<token>[^\"]+)\"")]
    private static partial Regex AntiforgeryTokenPattern();
}
