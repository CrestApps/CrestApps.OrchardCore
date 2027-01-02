using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules.Manifest;
using OrchardCore.RateLimits;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The anonymous webhook endpoints of the professional services integrations (WP16-T01 threat models, integrations, denial of service):
/// each carries a rate-limit group held per sending address, and its feature turns on Rate Limits so the limit always
/// applies. Without them a flood of forged calls reaches the connection lookup, the secret read and the signature check
/// on every request.
/// </summary>
public sealed class ProfessionalServicesWebhookRateLimitTests
{
    public static TheoryData<string> Features()
        =>
        [
            global::CrestApps.OrchardCore.Integrations.Rmm.RmmConstants.Features.Rmm,
            global::CrestApps.OrchardCore.AccountingSync.AccountingSyncConstants.Features.AccountingSync,
            EmailChannelConstants.Features.MicrosoftGraph,
            EmailChannelConstants.Features.Gmail,
        ];

    [Theory]
    [MemberData(nameof(Features))]
    public void TheFeaturesWithAWebhookEndpoint_TurnOnRateLimits(string featureId)
    {
        // Arrange
        var assemblies = new[] { typeof(RmmWebhookEndpoint).Assembly, typeof(AccountingWebhookEndpoint).Assembly, typeof(GmailStartup).Assembly };

        // Act
        var feature = assemblies
            .SelectMany(assembly => assembly.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>())
            .Single(attribute => attribute.Id == featureId && attribute.GetType() == typeof(FeatureAttribute));

        // Assert
        Assert.Contains(OrchardCoreFeatureIds.RateLimits, feature.Dependencies);
    }

    [Fact]
    public void TheRmmWebhookEndpoint_IsInItsRateLimitGroup_HeldPerAddress()
    {
        // Arrange
        var app = App(services => services.AddScoped<RmmWebhookReceiver>(_ => null));

        // Act
        app.AddRmmWebhookEndpoint();
        var groups = Groups(app);
        var limits = Limits(new global::CrestApps.OrchardCore.Integrations.Rmm.RateLimitsStartup());

        // Assert
        Assert.Equal([RmmWebhookEndpoint.RateLimitGroup], groups);
        Assert.Contains(limits.GroupRateLimits, limit => limit.GroupName == RmmWebhookEndpoint.RateLimitGroup);
    }

    [Fact]
    public void TheAccountingWebhookEndpoint_IsInItsRateLimitGroup_HeldPerAddress()
    {
        // Arrange
        var app = App(services => services
            .AddScoped(_ => Mock.Of<ISiteService>())
            .AddScoped(_ => Mock.Of<ISecretManager>()));

        // Act
        app.AddAccountingWebhookEndpoint();
        var groups = Groups(app);
        var limits = Limits(new global::CrestApps.OrchardCore.AccountingSync.RateLimitsStartup());

        // Assert
        Assert.Equal([AccountingWebhookEndpoint.RateLimitGroup], groups);
        Assert.Contains(limits.GroupRateLimits, limit => limit.GroupName == AccountingWebhookEndpoint.RateLimitGroup);
    }

    [Fact]
    public void TheEmailPushEndpoints_AreInTheirRateLimitGroup_HeldPerAddress()
    {
        // Arrange: the Microsoft Graph and Gmail "new mail" notifications, posted anonymously.
        var app = App(services => services
            .AddScoped(_ => Mock.Of<ISiteService>())
            .AddScoped(_ => Mock.Of<IEmailSecretProtector>())
            .AddScoped<GmailPushNotifications>(_ => null)
            .AddScoped<MicrosoftGraphNotifications>(_ => null)
            .AddLogging());

        // Act
        app.AddMicrosoftGraphNotificationEndpoint();
        app.AddGmailPushEndpoint();
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).ToList();
        var limits = Limits(new EmailPushRateLimitsStartup());

        // Assert: both endpoints, not only one of them, carry the group.
        Assert.Equal(2, endpoints.Count);
        Assert.All(endpoints, endpoint => Assert.Contains(
            EmailPushEndpoints.RateLimitGroup,
            endpoint.Metadata.GetOrderedMetadata<IRateLimitGroupMetadata>().SelectMany(metadata => metadata.GroupNames)));
        Assert.Contains(limits.GroupRateLimits, limit => limit.GroupName == EmailPushEndpoints.RateLimitGroup);
    }

    // A host whose services answer the endpoint's parameters, so building the endpoint reads its metadata.
    private static WebApplication App(Action<IServiceCollection> configure)
    {
        var builder = WebApplication.CreateSlimBuilder();

        builder.Services.AddSingleton(_ => Mock.Of<IShellHost>());
        builder.Services.AddSingleton(new ShellSettings());
        configure(builder.Services);

        return builder.Build();
    }

    private static string[] Groups(WebApplication app)
        => [.. ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .SelectMany(endpoint => endpoint.Metadata.GetOrderedMetadata<IRateLimitGroupMetadata>())
            .SelectMany(metadata => metadata.GroupNames)
            .Distinct(StringComparer.Ordinal)];

    private static RateLimitsOptions Limits(global::OrchardCore.Modules.StartupBase startup)
    {
        var services = new ServiceCollection();

        startup.ConfigureServices(services);

        return services.BuildServiceProvider().GetRequiredService<IOptions<RateLimitsOptions>>().Value;
    }
}
