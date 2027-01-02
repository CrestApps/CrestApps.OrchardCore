using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests.Hosting;

/// <summary>
/// A site in Chicago whose time a test sets, and which sends nothing outside.
/// </summary>
public sealed class SimulationSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// The audience of the tokens the site issues.
    /// </summary>
    public const string TokenAudience = "simulation-site";

    /// <summary>
    /// The time zone of the site.
    /// </summary>
    public const string TimeZone = "America/Chicago";

    /// <summary>
    /// The address that answers with the name of the user a bearer token is for.
    /// </summary>
    public const string WhoAmIPath = "who-am-i";

    private static readonly string[] _features =
    [
        InvoicingConstants.Features.Area,
        "OrchardCore.Email",
        "OrchardCore.Sms",
        "OrchardCore.Notifications",
        "OrchardCore.Notifications.Email",
        "OrchardCore.Workflows.Http",
        MessagingConstants.Feature.Email,
        "OrchardCore.OpenId.Management",
        "OrchardCore.OpenId.Server",
        "OrchardCore.OpenId.Validation",
    ];

    /// <summary>
    /// Gets the site's clock: Monday 7 December 2026, 9 in the morning in Chicago, standing still.
    /// </summary>
    public SimulationClock Clock { get; } = SimulationClock.StandingAt(SimulationClock.ToUtc(new DateTime(2026, 12, 7, 9, 0, 0), TimeZone));

    /// <summary>
    /// Gets what the site would have sent.
    /// </summary>
    public OutboundRecorder Outbound { get; } = new();

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SimulationSiteFixture).Assembly,
            Name = "simulation",
            SiteTimeZone = TimeZone,
            RunBackgroundTasks = false,
            Clock = Clock,
            Outbound = Outbound,
            ConfigureOrchard = builder => builder.Configure((_, routes, _) => routes.MapGet(WhoAmIPath, async (HttpContext context) =>
            {
                var signedIn = await context.AuthenticateAsync("Api");

                return signedIn.Succeeded ? Results.Text(signedIn.Principal.Identity.Name) : Results.Unauthorized();
            })),
        });

        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);
        await Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
        {
            ["name"] = "SignIn",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "OpenIdServerSettings",
                    ["AccessTokenFormat"] = "DataProtection",
                    ["EnableTokenEndpoint"] = true,
                    ["AllowPasswordFlow"] = true,
                },
                new JsonObject { ["name"] = "OpenIdValidationSettings", ["Tenant"] = ShellSettings.DefaultShellName },
                new JsonObject { ["name"] = "OpenIdScope", ["ScopeName"] = "site", ["DisplayName"] = "Site", ["Resources"] = TokenAudience },
                new JsonObject
                {
                    ["name"] = "OpenIdApplication",
                    ["ClientId"] = "assistant",
                    ["DisplayName"] = "Assistant",
                    ["Type"] = "confidential",
                    ["ConsentType"] = "implicit",
                    ["ClientSecret"] = "assistant-secret-0123456789",
                    ["AllowPasswordFlow"] = true,
                    ["ScopeEntries"] = new JsonArray(new JsonObject { ["Name"] = "site" }, new JsonObject { ["Name"] = "roles" }),
                }),
        });
    }

    /// <summary>
    /// Runs an operation in the site.
    /// </summary>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs an operation in the site.
    /// </summary>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}
