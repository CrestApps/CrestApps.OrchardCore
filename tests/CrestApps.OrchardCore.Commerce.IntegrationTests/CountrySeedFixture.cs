using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Environment.Shell;
using YesSql;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A host whose tests set up tenants with the Address Countries feature. Background tasks run when a test says so.
/// </summary>
public sealed class CountrySeedFixture : IAsyncLifetime
{
    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets or sets what a content handler of the site does before a country is saved, in every tenant of the host.
    /// </summary>
    public Func<CreateContentContext, ISession, Task> CreatingCountry { get; set; }

    /// <summary>
    /// Gets or sets what a content handler of the site does after a country is given to the session, in every tenant of
    /// the host.
    /// </summary>
    public Func<CreateContentContext, ISession, Task> CreatedCountry { get; set; }

    /// <summary>
    /// Gets the time the seed measures itself with.
    /// </summary>
    public ManualTimeProvider Time { get; } = new();

    /// <summary>
    /// Gets the codes of the countries the content handlers were called for, saved or not.
    /// </summary>
    public List<string> HandledCountries { get; } = [];

    /// <summary>
    /// Gets the errors the seed logged.
    /// </summary>
    public List<string> SeedErrors { get; } = [];

    /// <summary>
    /// Reads a table that does not exist, as the handler of a feature whose own setup failed does. Orchard Core logs the
    /// error and goes on, and YesSql saves nothing more of that session without saying so.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>A task.</returns>
    public static Task FailAsync(ISession session)
        => session.QueryIndex<TableNobodyCreatedIndex>().CountAsync();

    /// <summary>
    /// Takes the content handlers' work away again and forgets the countries they were called for and the errors.
    /// </summary>
    public void ResetHandlers()
    {
        CreatingCountry = null;
        CreatedCountry = null;
        HandledCountries.Clear();
        SeedErrors.Clear();
    }

    public async ValueTask InitializeAsync()
    {
        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(CountrySeedFixture).Assembly,
            Name = "country-seed",
            RunBackgroundTasks = false,
            ConfigureServices = services => services.AddSingleton<ILoggerProvider>(new SeedErrorLoggerProvider(SeedErrors)),
            ConfigureOrchard = builder => builder.ConfigureServices(services => services
                .AddSingleton(this)
                .AddSingleton<TimeProvider>(Time)
                .AddScoped<IContentHandler, TestCountryHandler>()),
        });

        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe);
    }

    /// <summary>
    /// Runs the pending resumable steps of a tenant once, as the background task does every minute.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>A task.</returns>
    public Task RunStepsAsync(TestTenant tenant)
        => RunStepsUntilStoppedAsync(tenant, TestContext.Current.CancellationToken);

    /// <summary>
    /// Runs the pending resumable steps of a tenant once, or until the site shuts down during the run.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="stopping">The token that tells the site shuts down.</param>
    /// <returns>A task.</returns>
    public Task RunStepsUntilStoppedAsync(TestTenant tenant, CancellationToken stopping)
        => Host.InTenantAsync(tenant.Name, services => services.GetRequiredService<ResumableSteps>().RunPendingInScopesAsync(
            services.GetServices<IResumableStep>().Select(step => step.Name),
            NullLogger.Instance,
            stopping));

    /// <summary>
    /// Reads the published countries kept as content.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The countries' content items.</returns>
    public Task<List<ContentItem>> GetCountryItemsAsync(TestTenant tenant)
        => Host.InTenantAsync(tenant.Name, async services => (await services.GetRequiredService<ISession>()
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == AddressConstants.Country && index.Published)
            .ListAsync(TestContext.Current.CancellationToken)).ToList());

    /// <summary>
    /// Reads the countries the site offers, such as in an address form.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The countries.</returns>
    public Task<IReadOnlyList<CountryInfo>> GetOfferedCountriesAsync(TestTenant tenant)
        => Host.InTenantAsync(tenant.Name, async services => await services.GetRequiredService<ICountryService>().GetCountriesAsync());

    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}

/// <summary>
/// Stands in for the content handlers a site can have, doing what a test asks for.
/// </summary>
internal sealed class TestCountryHandler : ContentHandlerBase
{
    private readonly ISession _session;
    private readonly CountrySeedFixture _fixture;

    public TestCountryHandler(
        ISession session,
        CountrySeedFixture fixture)
    {
        _session = session;
        _fixture = fixture;
    }

    public override async Task CreatingAsync(CreateContentContext context)
    {
        if (context.ContentItem.ContentType != AddressConstants.Country)
        {
            return;
        }

        _fixture.HandledCountries.Add(context.ContentItem.GetCountryCode());

        if (_fixture.CreatingCountry is { } creating)
        {
            await creating(context, _session);
        }
    }

    public override async Task CreatedAsync(CreateContentContext context)
    {
        if (context.ContentItem.ContentType == AddressConstants.Country && _fixture.CreatedCountry is { } created)
        {
            await created(context, _session);
        }
    }
}

/// <summary>
/// Keeps the errors the seed logs.
/// </summary>
internal sealed class SeedErrorLoggerProvider : ILoggerProvider
{
    private readonly List<string> _errors;

    public SeedErrorLoggerProvider(List<string> errors)
    {
        _errors = errors;
    }

    public ILogger CreateLogger(string categoryName)
        => categoryName.EndsWith(".CountrySeedStep", StringComparison.Ordinal) ? new ErrorLogger(_errors) : NullLogger.Instance;

    public void Dispose()
    {
    }

    private sealed class ErrorLogger : ILogger
    {
        private readonly List<string> _errors;

        public ErrorLogger(List<string> errors)
        {
            _errors = errors;
        }

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                _errors.Add(formatter(state, exception));
            }
        }
    }
}

/// <summary>
/// An index whose table no migration creates.
/// </summary>
internal sealed class TableNobodyCreatedIndex : MapIndex
{
}
