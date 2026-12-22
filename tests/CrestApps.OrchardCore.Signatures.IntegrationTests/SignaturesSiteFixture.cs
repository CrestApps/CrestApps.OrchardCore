using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Waivers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Signatures.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Signatures suite: the Default tenant set up blank with Signatures, the Timeline,
/// Workflows, Waivers and its signing links, and a front-end theme the public signing page renders in.
/// </summary>
public sealed class SignaturesSiteFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        "OrchardCore.Workflows",
        "CrestApps.OrchardCore.Timeline",
        SignaturesConstants.Features.Signatures,
        WaiversConstants.Features.Waivers,
        WaiversConstants.Features.SigningLinks,
    ];

    private OrchardTestHost _host;

    /// <summary>
    /// Gets what goes wrong on purpose.
    /// </summary>
    public SignatureFaults Faults { get; } = new();

    /// <summary>
    /// Gets the address of the host.
    /// </summary>
    public Uri BaseAddress => _host.BaseAddress;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SignaturesSiteFixture).Assembly,
            Name = "signatures",
            RunBackgroundTasks = false,
            SiteTimeZone = "America/Los_Angeles",
            ConfigureOrchard = orchardCore => orchardCore.ConfigureServices(services =>
            {
                services.AddSingleton(Faults);
                services.AddScoped<ISignatureObserver, FaultyObserver>();
                services.AddScoped<IAttachmentAccessProvider, LockedRecordAccess>();
                services.Replace(ServiceDescriptor.Scoped<ISignatureCertificateService, FaultyCertificates>());
            }),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);

        await InTenantAsync(services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "SignaturesTestTheme",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "feature",
                    ["enable"] = new JsonArray("CrestApps.OrchardCore.StorefrontTheme"),
                },
                new JsonObject
                {
                    ["name"] = "Themes",
                    ["Site"] = "CrestApps.OrchardCore.StorefrontTheme",
                }),
        }));
    }

    /// <summary>
    /// Turns a feature of the Default tenant on or off.
    /// </summary>
    public Task SetFeatureAsync(string featureId, bool enabled)
        => InTenantAsync(services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "SignaturesTestFeature",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "feature",
                [enabled ? "enable" : "disable"] = new JsonArray(featureId),
            }),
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
