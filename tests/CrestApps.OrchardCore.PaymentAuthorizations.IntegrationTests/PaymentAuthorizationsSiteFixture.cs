using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Notifications;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Payment Authorizations suite: the Default tenant set up blank with Payment
/// Authorizations, the Timeline, Notifications, Workflows, recipes and deployment, and a front-end theme the payer's pages render in.
/// </summary>
public sealed class PaymentAuthorizationsSiteFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        "OrchardCore.Workflows",
        "OrchardCore.Deployment",
        "OrchardCore.Notifications",
        TimelineConstants.Features.Timeline,
        PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
    ];

    private OrchardTestHost _host;

    /// <summary>
    /// Gets what the observer of the suite was told.
    /// </summary>
    public ObservedAuthorizations Observed { get; } = new();

    /// <summary>
    /// Gets what goes wrong with signature requests on purpose.
    /// </summary>
    public SignatureRequestFaults Faults { get; } = new();

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(PaymentAuthorizationsSiteFixture).Assembly,
            Name = "payment-authorizations",
            RunBackgroundTasks = false,
            SiteTimeZone = "America/Los_Angeles",
            ConfigureOrchard = orchardCore => orchardCore.ConfigureServices(services =>
            {
                services.AddSingleton(Observed);
                services.AddSingleton(Faults);
                services.AddSingleton(NotificationFaults);
                services.AddSingleton(EmailAnswers);
                services.Replace(ServiceDescriptor.Scoped<ISignatureRequestService, FaultySignatureRequests>());
                services.AddScoped<ISignatureOwnerProvider, FaultySignatureOwner>();
                services.AddScoped<IPaymentAuthorizationObserver, RecordingObserver>();
            })

            // After the modules that register the real ones.
            .ConfigureServices(
                services =>
                {
                    services.Replace(ServiceDescriptor.Scoped<INotificationService, FaultyNotifications>());
                    services.Replace(ServiceDescriptor.Scoped<ITemplatedEmailOutbox, AnsweredEmails>());
                },
                order: 10_000),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);

        await RunRecipeAsync(
            new JsonObject
            {
                ["name"] = "feature",
                ["enable"] = new JsonArray("CrestApps.OrchardCore.StorefrontTheme"),
            },
            new JsonObject
            {
                ["name"] = "Themes",
                ["Site"] = "CrestApps.OrchardCore.StorefrontTheme",
            });
    }

    /// <summary>
    /// Gets who can't be notified on purpose.
    /// </summary>
    public NotificationFaults NotificationFaults { get; } = new();

    /// <summary>
    /// Gets what becomes of the e-mails a test names.
    /// </summary>
    public EmailAnswers EmailAnswers { get; } = new();

    /// <summary>
    /// Runs the steps of a recipe.
    /// </summary>
    public Task RunRecipeAsync(params JsonNode[] steps)
        => InTenantAsync(services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "PaymentAuthorizationsTest",
            ["steps"] = new JsonArray(steps),
        }));

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Creates an HTTP client with cookies, signed in when a user name is given.
    /// </summary>
    public Task<HttpClient> CreateClientAsync(string userName = null)
        => _host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}
