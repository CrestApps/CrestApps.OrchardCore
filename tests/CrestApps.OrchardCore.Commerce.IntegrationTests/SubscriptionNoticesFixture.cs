using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store with subscriptions, the test payment provider and Follow-ups, whose e-mails land in a folder and whose clock a
/// test moves. Background tasks run when a test says so.
/// </summary>
public sealed class SubscriptionNoticesFixture : IAsyncLifetime
{
    private OrchardTestHost _host;

    /// <summary>
    /// Gets the clock of the store.
    /// </summary>
    public TestClock Clock { get; } = new();

    /// <summary>
    /// Gets the address of the store.
    /// </summary>
    public Uri Address => _host.BaseAddress;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SubscriptionNoticesFixture).Assembly,
            Name = "subscription-notices",
            RunBackgroundTasks = false,
            ConfigureOrchard = builder => builder.ConfigureServices(services => services.AddSingleton<IClock>(Clock)),
        });

        await _host.SetupTenantAsync(
            ShellSettings.DefaultShellName,
            OrchardTestHost.BlankRecipe,
            SubscriptionConstants.Features.Area,
            CheckoutConstants.Features.TestProvider,
            FollowUpsConstants.Features.FollowUps,
            "OrchardCore.Email.Smtp");

        await _host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
        {
            ["name"] = "Mail",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                ["BaseUrl"] = _host.BaseAddress.ToString(),
                ["TimeZoneId"] = "UTC",
                ["EmailSettings"] = new JsonObject { ["DefaultProviderName"] = "SMTP" },
                ["SmtpSettings"] = new JsonObject
                {
                    ["IsEnabled"] = true,
                    ["DefaultSender"] = "store@example.com",
                    ["DeliveryMethod"] = "SpecifiedPickupDirectory",
                    ["PickupDirectoryLocation"] = "outbox",
                },
            }),
        });

        await _host.ShellHost.ReleaseShellContextAsync(_host.GetSettings(ShellSettings.DefaultShellName));

        // The routes that links are made from exist once the store answered a request, as they do before its background tasks run.
        using var client = await CreateClientAsync();
        using var _ = await client.GetAsync("/", TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Moves the clock to noon of the next Monday, when the send window is open for days.
    /// </summary>
    public void StartOnMondayNoon()
    {
        var now = Now;
        var monday = now.Date.AddDays(((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7 + 7).AddHours(12);

        Clock.Offset += monday - now;
    }

    /// <summary>
    /// Gets the time in the store, in UTC.
    /// </summary>
    public DateTime Now => ((IClock)Clock).UtcNow;

    /// <summary>
    /// Creates a monthly agreement of 25 dollars the test provider bills.
    /// </summary>
    /// <param name="email">The subscriber's address.</param>
    /// <param name="change">What else is particular to it.</param>
    /// <returns>The id of the agreement.</returns>
    public Task<string> SubscribeAsync(string email, Action<Subscription> change = null)
        => InTenantAsync(async services =>
        {
            var subscriptions = services.GetRequiredService<ISubscriptionManager>();
            var subscription = await subscriptions.NewAsync();

            subscription.Title = "Garden club";
            subscription.Status = SubscriptionStatus.Active;
            subscription.OwnerKind = CustomerOwnerKind.Guest;
            subscription.OwnerId = "guest-" + Guid.NewGuid().ToString("N")[..8];
            subscription.GuestContactName = "Sam Lee";
            subscription.GuestContactEmail = email;
            subscription.ProviderKey = "test";
            subscription.ProviderSubscriptionId = "test_sub_" + Guid.NewGuid().ToString("N")[..8];
            subscription.Currency = "USD";
            subscription.Amount = 25m;
            subscription.BillingDuration = 1;
            subscription.DurationType = DurationType.Month;
            subscription.CyclesBilled = 3;
            subscription.CurrentPeriodStartUtc = Now.AddMonths(-1);
            subscription.CurrentPeriodEndUtc = Now;
            subscription.NextBillingUtc = Now;
            subscription.CreatedUtc = Now.AddMonths(-4);
            subscription.UpdatedUtc = Now;
            change?.Invoke(subscription);

            await subscriptions.CreateAsync(subscription);

            return subscription.ItemId;
        });

    /// <summary>
    /// Reports that the renewal of an agreement failed.
    /// </summary>
    /// <param name="id">The id of the agreement.</param>
    public Task FailRenewalAsync(string id)
        => InTenantAsync(services => services.GetRequiredService<ISubscriptionLifecycleService>().MarkPastDueAsync(id, "The card was declined.", TestContext.Current.CancellationToken));

    /// <summary>
    /// Returns an agreement as it is stored now.
    /// </summary>
    /// <param name="id">The id of the agreement.</param>
    public Task<Subscription> FindAsync(string id)
        => InTenantAsync(async services => await services.GetRequiredService<ISubscriptionManager>().FindByIdAsync(id, TestContext.Current.CancellationToken));

    /// <summary>
    /// Moves the clock on and sends the notices that are due.
    /// </summary>
    /// <param name="time">How far the clock moves.</param>
    public async Task PassAsync(TimeSpan time)
    {
        Clock.Offset += time;
        await InTenantAsync(services => services.GetRequiredService<FollowUpProcessor>().RunDueAsync());
    }

    /// <summary>
    /// Runs the task that ends the agreements whose time is over, once.
    /// </summary>
    public Task SweepAsync()
        => InTenantAsync(async services =>
        {
            await services.GetServices<IBackgroundTask>().Single(task => task.GetType().Name == "SubscriptionLifecycleBackgroundTask").DoWorkAsync(services, TestContext.Current.CancellationToken);

            return true;
        });

    /// <summary>
    /// Returns the e-mails sent to an address, the oldest first.
    /// </summary>
    /// <param name="email">The address.</param>
    public IReadOnlyList<MimeMessage> EmailsTo(string email)
    {
        var outbox = Path.Combine(_host.ContentRootPath, "Sites", ShellSettings.DefaultShellName, "Emails", "outbox");

        return Directory.Exists(outbox)
            ? [.. new DirectoryInfo(outbox).EnumerateFiles("*.eml")
                .OrderBy(file => file.LastWriteTimeUtc)
                .Select(file => MimeMessage.Load(file.FullName))
                .Where(message => message.To.Mailboxes.Any(mailbox => mailbox.Address == email))]
            : [];
    }

    /// <summary>
    /// Opens a browser without cookies or a signed-in user.
    /// </summary>
    public Task<HttpClient> CreateClientAsync()
        => _host.CreateClientAsync(Address, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>
    /// Turns a feature off.
    /// </summary>
    /// <param name="featureId">The id of the feature.</param>
    public async Task DisableFeatureAsync(string featureId)
    {
        await InTenantAsync(async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            await features.DisableFeaturesAsync((await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == featureId), force: true);

            return true;
        });
        await _host.ShellHost.ReleaseShellContextAsync(_host.GetSettings(ShellSettings.DefaultShellName));
    }

    /// <summary>
    /// Runs an operation in the store.
    /// </summary>
    /// <typeparam name="T">The type of its result.</typeparam>
    /// <param name="operation">The operation.</param>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}
