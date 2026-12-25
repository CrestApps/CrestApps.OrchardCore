using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Data;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A real Orchard Core host whose Default tenant has every feature of the money modules enabled (the Commerce, Payment
/// Providers and Subscriptions categories) and Rate Limits, so the tenant's endpoint data source holds every route those
/// modules map, minimal APIs and MVC actions alike, with the metadata the request pipeline sees.
/// </summary>
public sealed class CommerceEndpointsFixture : IAsyncLifetime
{
    /// <summary>
    /// The feature categories of the modules that take payments, hand over goods or check a code or token.
    /// </summary>
    public static readonly string[] MoneyCategories = ["Commerce", "Payment Providers", "Subscriptions"];

    private WebApplication _application;
    private string _applicationDataPath;

    public IShellHost ShellHost { get; private set; }

    /// <summary>
    /// Gets the endpoints of the Default tenant once its pipeline is built.
    /// </summary>
    public IReadOnlyList<Endpoint> Endpoints { get; private set; } = [];

    /// <summary>
    /// Gets the ids of the modules (their assembly names) that have a feature in one of <see cref="MoneyCategories"/>.
    /// </summary>
    public IReadOnlySet<string> MoneyModules { get; private set; } = new HashSet<string>();

    /// <summary>
    /// Gets the ids of the features of <see cref="MoneyModules"/> that were enabled.
    /// </summary>
    public IReadOnlyList<string> EnabledFeatures { get; private set; } = [];

    public async ValueTask InitializeAsync()
    {
        _applicationDataPath = Path.Combine(Path.GetTempPath(), $"crestapps-endpoints-{Guid.NewGuid():N}");
        var webRootPath = Path.Combine(_applicationDataPath, "wwwroot");
        Directory.CreateDirectory(webRootPath);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(CommerceEndpointsFixture).Assembly.FullName,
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

        await SetupAsync();

        await InTenantAsync(async services =>
        {
            var extensions = services.GetRequiredService<IExtensionManager>();
            var money = extensions.GetFeatures()
                .Where(feature => MoneyCategories.Contains(feature.Category, StringComparer.OrdinalIgnoreCase))
                .ToList();

            MoneyModules = money.Select(feature => feature.Extension.Id).ToHashSet(StringComparer.Ordinal);

            var featuresManager = services.GetRequiredService<IShellFeaturesManager>();
            var available = await featuresManager.GetAvailableFeaturesAsync();
            var toEnable = available
                .Where(feature => feature.Id == "OrchardCore.RateLimits" || MoneyModules.Contains(feature.Extension.Id))
                .ToList();

            EnabledFeatures = toEnable.Select(feature => feature.Id).Order(StringComparer.Ordinal).ToList();

            await featuresManager.EnableFeaturesAsync(toEnable, force: true);
        });

        // The tenant builds its pipeline, and with it its endpoints, on its first request.
        var port = new Uri(_application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.First()).Port;

        using (var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") })
        {
            using var response = await http.GetAsync("/", TestContext.Current.CancellationToken);
        }

        var settings = ShellHost.TryGetSettings(ShellSettings.DefaultShellName, out var found) ? found : throw new InvalidOperationException("No Default tenant.");
        var shell = await ShellHost.GetOrCreateShellContextAsync(settings);

        Endpoints = shell.ServiceProvider.GetRequiredService<EndpointDataSource>().Endpoints;
    }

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

        // The site was stopped and its database connections released, so its folder is free. One the operating system
        // still holds is left to the temporary folder's own cleanup rather than waited on.
        try
        {
            Directory.Delete(_applicationDataPath, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left for the temporary folder's cleanup.
        }
    }

    private async Task InTenantAsync(Func<IServiceProvider, Task> operation)
    {
        var settings = ShellHost.TryGetSettings(ShellSettings.DefaultShellName, out var found) ? found : throw new InvalidOperationException("No Default tenant.");

        await using var scope = await ShellHost.GetScopeAsync(settings);
        await scope.UsingAsync(async shellScope =>
        {
            var services = shellScope.ServiceProvider;
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = new DefaultHttpContext { RequestServices = services };

            try
            {
                await operation(services);
            }
            finally
            {
                accessor.HttpContext = null;
            }
        });
    }

    private async Task SetupAsync()
    {
        var settings = ShellHost.TryGetSettings(ShellSettings.DefaultShellName, out var found) ? found : null;
        var errors = new Dictionary<string, string>();

        await using var scope = await ShellHost.GetScopeAsync(settings);
        await scope.UsingAsync(async shellScope =>
        {
            var services = shellScope.ServiceProvider;
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = new DefaultHttpContext { RequestServices = services };

            var setup = services.GetRequiredService<ISetupService>();
            var recipe = (await setup.GetSetupRecipesAsync()).First(candidate => candidate.Name == "Blank");

            await setup.SetupAsync(new SetupContext
            {
                ShellSettings = settings,
                EnabledFeatures = [],
                Errors = errors,
                Recipe = recipe,
                Properties =
                {
                    [SetupConstants.SiteName] = "Commerce endpoint tests",
                    [SetupConstants.AdminUsername] = "admin",
                    [SetupConstants.AdminEmail] = "admin@example.com",
                    [SetupConstants.AdminPassword] = "Password1!",
                    [SetupConstants.DatabaseProvider] = DatabaseProviderValue.Sqlite,
                    [SetupConstants.DatabaseName] = "OrchardCore.db",
                    [SetupConstants.DatabaseTablePrefix] = string.Empty,
                },
            });

            accessor.HttpContext = null;
        });

        Assert.Empty(errors);
    }
}

[CollectionDefinition(Name)]
public sealed class CommerceEndpointsCollection : ICollectionFixture<CommerceEndpointsFixture>
{
    public const string Name = "Commerce endpoints";
}
