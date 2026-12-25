using System.Security.Claims;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Invoicing;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// A real SQLite store with the Expenses core services, so expense commands run as on a site: each in its own scope,
/// with its own session. Exchange rates come from <see cref="Rates"/>, permissions from <see cref="Granted"/>.
/// </summary>
internal sealed class ExpensesTestHarness : IAsyncDisposable
{
    public static readonly DateTime Now = new(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);

    private readonly string _path;
    private readonly ServiceProvider _provider;

    private ExpensesTestHarness(string path, IStore store, ServiceProvider provider)
    {
        _path = path;
        Store = store;
        _provider = provider;
    }

    public IStore Store { get; }

    public ServiceProvider Services => _provider;

    /// <summary>
    /// The rates to the base currency, by currency and day: one unit of the currency is worth this many of the base.
    /// </summary>
    public Dictionary<(string Currency, DateOnly Date), decimal> Rates { get; } = [];

    /// <summary>
    /// The permissions each user holds, by user id.
    /// </summary>
    public Dictionary<string, HashSet<string>> Granted { get; } = new(StringComparer.Ordinal);

    public ExpenseSettings Settings { get; } = new() { DuplicateWindowDays = 1 };

    public static async Task<ExpensesTestHarness> CreateAsync(string baseCurrency = "USD", Action<IServiceCollection> configureServices = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-expenses-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        store.RegisterIndexes([new ExpenseReportIndexProvider(), new ExpenseItemIndexProvider(), new ExpenseCategoryIndexProvider(), new ExpensePolicyIndexProvider(), new MileageRateIndexProvider()], ExpensesConstants.CollectionName);

        await store.InitializeAsync(cancellationToken);
        await store.InitializeCollectionAsync(ExpensesConstants.CollectionName, cancellationToken);

        await using (var connection = store.Configuration.ConnectionFactory.CreateConnection())
        {
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            await ExpensesIndexSchema.CreateAsync(new SchemaBuilder(store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        ExpensesTestHarness harness = null;
        var services = new ServiceCollection();

        services.AddSingleton(store);
        services.AddScoped(_ => store.CreateSession());
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance));
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == Now));
        services.AddSingleton<INumberSeries>(new InvoicingTestHarness.FakeNumberSeries());

        var site = new SiteSettings();
        services.AddSingleton(_ =>
        {
            site.Put(harness.Settings);

            return Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site));
        });

        var rates = new Mock<IExchangeRateService>();
        rates.Setup(service => service.GetBaseCurrencyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(baseCurrency);
        rates
            .Setup(service => service.GetRateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string currency, string to, DateOnly date, CancellationToken _) =>
                string.Equals(currency, to, StringComparison.OrdinalIgnoreCase)
                    ? new ExchangeRateQuote(1m, date, "Same")
                    : harness.Rates.TryGetValue((currency.ToUpperInvariant(), date), out var rate) ? new ExchangeRateQuote(rate, date, "Test") : null);
        services.AddSingleton(rates.Object);

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
            {
                var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
                var granted = userId is not null && harness.Granted.TryGetValue(userId, out var names) ? names : [];

                return requirements.OfType<PermissionRequirement>().All(requirement => granted.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed();
            });
        services.AddSingleton(authorization.Object);

        services.AddExpensesCore();
        configureServices?.Invoke(services);

        harness = new ExpensesTestHarness(path, store, services.BuildServiceProvider());

        return harness;
    }

    /// <summary>
    /// A signed-in user with the given id, name and roles.
    /// </summary>
    public static ClaimsPrincipal User(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Name, userId) };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    /// <summary>
    /// Grants permissions to a user.
    /// </summary>
    public void Grant(string userId, params Permission[] permissions)
    {
        if (!Granted.TryGetValue(userId, out var names))
        {
            Granted[userId] = names = new HashSet<string>(StringComparer.Ordinal);
        }

        foreach (var permission in permissions)
        {
            names.Add(permission.Name);
        }
    }

    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work, ClaimsPrincipal user = null)
    {
        await using var scope = _provider.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = user is null ? null : new DefaultHttpContext { User = user, RequestServices = scope.ServiceProvider };

        try
        {
            var result = await work(scope.ServiceProvider);

            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

            return result;
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    public Task<ExpenseResult> RunAsync(Func<IExpenseReportService, Task<ExpenseResult>> command, ClaimsPrincipal user = null)
        => InScopeAsync(services => command(services.GetRequiredService<IExpenseReportService>()), user);

    public Task<ExpenseCategory> AddCategoryAsync(string name, Action<ExpenseCategory> configure = null)
        => AddAsync(new ExpenseCategory { Name = name }, configure);

    public Task<ExpensePolicy> AddPolicyAsync(string name, Action<ExpensePolicy> configure = null)
        => AddAsync(new ExpensePolicy { Name = name }, configure);

    public Task<MileageRate> AddMileageRateAsync(string name, Action<MileageRate> configure = null)
        => AddAsync(new MileageRate { Name = name }, configure);

    public Task<ExpenseReport> FindReportAsync(string reportId)
        => InScopeAsync(async services => await services.GetRequiredService<ExpenseReportStore>().FindByIdAsync(reportId, TestContext.Current.CancellationToken));

    /// <summary>
    /// Creates a draft report for the user.
    /// </summary>
    public async Task<ExpenseReport> CreateReportAsync(string userId, string title = "Trip")
    {
        var created = await RunAsync(service => service.CreateAsync(userId, userId, title, TestContext.Current.CancellationToken));

        Assert.True(created.Succeeded, string.Join(" ", created.Errors));

        return created.Report;
    }

    /// <summary>
    /// Adds an expense to a report as its owner.
    /// </summary>
    public async Task<ExpenseResult> AddItemAsync(string reportId, string userId, ExpenseItem item, params string[] roles)
        => await RunAsync(service => service.SaveItemAsync(reportId, item, TestContext.Current.CancellationToken), User(userId, roles));

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
            // The file is left for the temp folder's cleanup.
        }
    }

    private async Task<T> AddAsync<T>(T entry, Action<T> configure)
        where T : CrestApps.Core.Models.CatalogItem
    {
        entry.ItemId = global::OrchardCore.IdGenerator.GenerateId();
        configure?.Invoke(entry);

        return await InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<T>>();
            var validation = await manager.ValidateAsync(entry, TestContext.Current.CancellationToken);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

            await manager.CreateAsync(entry, TestContext.Current.CancellationToken);

            return entry;
        });
    }
}
