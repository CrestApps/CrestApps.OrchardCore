using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Data;
using OrchardCore.Email;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Tests.Agent.Tenants;

/// <summary>
/// The services of a call of a tool that creates or sets up a tenant, in the Default tenant: the tenants of the site, the
/// database providers of Orchard Core and a setup that records what it was given.
/// </summary>
internal sealed class TenantToolHarness
{
    private readonly List<ShellSettings> _tenants = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantToolHarness"/> class with the Default tenant.
    /// </summary>
    public TenantToolHarness()
    {
        _tenants.Add(new ShellSettings { Name = ShellSettings.DefaultShellName }.AsRunning());
    }

    /// <summary>
    /// Gets the values of the settings the tool saved for a new tenant, one entry for each tenant.
    /// </summary>
    public List<Dictionary<string, string>> Saved { get; } = [];

    /// <summary>
    /// Gets the setups the tool ran.
    /// </summary>
    public List<SetupContext> Setups { get; } = [];

    /// <summary>
    /// Gets or sets what happens during a setup, such as an error. The default succeeds.
    /// </summary>
    public Action<SetupContext> OnSetup { get; set; } = _ => { };

    /// <summary>
    /// Gets or sets what the connection check answers.
    /// </summary>
    public DbConnectionValidatorResult ConnectionResult { get; set; } = DbConnectionValidatorResult.DocumentTableNotFound;

    /// <summary>
    /// Gets the configuration of the Default tenant.
    /// </summary>
    public Dictionary<string, string> Configuration { get; } = [];

    /// <summary>
    /// Adds a tenant to the site.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="host">The host names.</param>
    /// <param name="prefix">The URL prefix.</param>
    /// <param name="running">Whether the tenant is set up.</param>
    /// <returns>The settings the site keeps in memory.</returns>
    public ShellSettings AddTenant(string name, string host = null, string prefix = null, bool running = true)
    {
        var settings = new ShellSettings
        {
            Name = name,
            RequestUrlHost = host,
            RequestUrlPrefix = prefix,
        };

        _tenants.Add(running ? settings.AsRunning() : settings.AsUninitialized());

        return settings;
    }

    /// <summary>
    /// Builds the services of a tool call.
    /// </summary>
    /// <returns>The service provider.</returns>
    public ServiceProvider Build()
    {
        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetAllSettings()).Returns(_tenants);

        foreach (var tenant in _tenants)
        {
            var settings = tenant;
            shellHost.Setup(host => host.TryGetSettings(tenant.Name, out settings)).Returns(true);
        }

        // The tool disposes the settings of a new tenant after they are saved, so their values are kept here.
        shellHost
            .Setup(host => host.UpdateShellSettingsAsync(It.IsAny<ShellSettings>()))
            .Callback((ShellSettings settings) => Saved.Add(new Dictionary<string, string>
            {
                ["Name"] = settings.Name,
                ["RequestUrlHost"] = settings.RequestUrlHost,
                ["RequestUrlPrefix"] = settings.RequestUrlPrefix,
                ["DatabaseProvider"] = settings["DatabaseProvider"],
                ["ConnectionString"] = settings["ConnectionString"],
                ["TablePrefix"] = settings["TablePrefix"],
                ["Schema"] = settings["Schema"],
                ["RecipeName"] = settings["RecipeName"],
                ["Secret"] = settings["Secret"],
            }))
            .Returns(Task.CompletedTask);

        var shellSettingsManager = new Mock<IShellSettingsManager>();
        shellSettingsManager.Setup(manager => manager.CreateDefaultSettings()).Returns(() => new ShellSettings());

        var setupService = new Mock<ISetupService>();
        setupService
            .Setup(service => service.GetSetupRecipesAsync())
            .ReturnsAsync([new RecipeDescriptor { Name = "Blog", IsSetupRecipe = true }]);
        setupService
            .Setup(service => service.SetupAsync(It.IsAny<SetupContext>()))
            .ReturnsAsync((SetupContext context) =>
            {
                Setups.Add(context);
                OnSetup(context);

                return "execution-1";
            });

        var emailAddressValidator = new Mock<IEmailAddressValidator>();
        emailAddressValidator.Setup(validator => validator.Validate(It.IsAny<string>())).Returns(true);

        var connectionValidator = new Mock<IDbConnectionValidator>();
        connectionValidator
            .Setup(validator => validator.ValidateAsync(It.IsAny<DbConnectionValidatorContext>()))
            .ReturnsAsync(() => ConnectionResult);

        var timeZone = new Mock<ITimeZone>();
        timeZone.SetupGet(zone => zone.TimeZoneId).Returns("Europe/Paris");

        var clock = new Mock<IClock>();
        clock.Setup(c => c.GetTimeZones()).Returns([timeZone.Object]);
        clock.Setup(c => c.GetSystemTimeZone()).Returns(timeZone.Object);

        var services = AgentToolTestContext.CreateServices();

        services.AddSingleton(_tenants[0]);
        services.AddSingleton(shellHost.Object);
        services.AddSingleton(shellSettingsManager.Object);
        services.AddSingleton(setupService.Object);
        services.AddSingleton(emailAddressValidator.Object);
        services.AddSingleton(connectionValidator.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton(Options.Create(new IdentityOptions()));
        services.AddSingleton<IShellConfiguration>(new ShellConfiguration(new ConfigurationBuilder().AddInMemoryCollection(Configuration).Build()));

        // The providers Orchard Core registers: the name is what the admin page shows, the value is what is stored.
        services.AddSingleton(new DatabaseProvider { Name = "Sql Server", Value = "SqlConnection", HasConnectionString = true, HasTablePrefix = true });
        services.AddSingleton(new DatabaseProvider { Name = "Sqlite", Value = "Sqlite", HasConnectionString = false, HasTablePrefix = false, IsDefault = true });
        services.AddSingleton(new DatabaseProvider { Name = "Postgres", Value = "Postgres", HasConnectionString = true, HasTablePrefix = true });

        return services.BuildServiceProvider();
    }
}
