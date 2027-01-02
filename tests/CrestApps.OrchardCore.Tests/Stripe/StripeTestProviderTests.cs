using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Telemetry;
using CrestApps.OrchardCore.Stripe.Endpoints;
using CrestApps.OrchardCore.Stripe.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// Issue 1853: Stripe's test mode runs beside the live one as a provider of its own, always with the test keys, and the
/// webhook accepts the events of both without letting the test secret vouch for a real payment.
/// </summary>
public sealed class StripeTestProviderTests
{
    private const string LiveSecret = "whsec_live";
    private const string TestSecret = "whsec_test";

    [Theory]
    [InlineData(true, "sk_test", "pk_test", true)]
    [InlineData(false, "sk_test", "pk_test", false)]
    [InlineData(true, null, "pk_test", false)]
    [InlineData(true, "sk_test", null, false)]
    public async Task ItIsOffered_OnlyBesideTheLiveMode_AndWithTheTestKeys(bool siteIsLive, string secretKey, string publishableKey, bool expected)
    {
        var provider = CreateProvider(siteIsLive, secretKey, publishableKey);

        Assert.Equal(expected, await provider.IsAvailableAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheGateway_UsesTheTestKeys_OnALiveSite()
    {
        var gateway = CreateGateway(siteIsLive: true, "sk_test", "pk_test");

        Assert.False(gateway.Options.IsLive);
        Assert.Equal("sk_test", gateway.Options.ApiKey);
        Assert.Equal("pk_test", gateway.Options.PublishableKey);
        Assert.Equal(TestSecret, gateway.Options.WebhookSecret);
    }

    [Fact]
    public void ItsCapabilities_KeepTestMoneyAwayFromRealDebts_AndRealCustomers()
    {
        var capabilities = CreateProvider(siteIsLive: true, "sk_test", "pk_test").Capabilities;

        Assert.Equal(GatewayMode.Testing, capabilities.GatewayMode);
        Assert.True(capabilities.RequiresTestPaymentAccess);
        Assert.False(capabilities.SupportsSavedPaymentMethods);
        Assert.False(capabilities.IsCardNotPresent);
    }

    [Theory]
    [InlineData(LiveSecret, true, StripeConstants.ProcessorKey)]
    [InlineData(TestSecret, false, StripeConstants.TestProcessorKey)]
    public void ALiveSite_TakesTheEventsOfBothModes(string secret, bool livemode, string expectedProvider)
    {
        var options = new StripeOptions { IsLive = true, WebhookSecret = LiveSecret };
        var (stripeEvent, outcome) = Verify(options, secret, livemode);

        Assert.Null(outcome);
        Assert.Equal(expectedProvider, CreateWebhookEndpoint.GetProcessorKey(stripeEvent, options));
    }

    [Theory]
    [InlineData(TestSecret, true)]
    [InlineData("whsec_other", false)]
    [InlineData("whsec_other", true)]
    public void ALiveSite_RefusesAnEventThatClaimsToBeLive_SignedWithTheTestSecret_AndAnyUnknownSignature(string secret, bool livemode)
    {
        var (stripeEvent, outcome) = Verify(new StripeOptions { IsLive = true, WebhookSecret = LiveSecret }, secret, livemode);

        Assert.Null(stripeEvent);
        Assert.Equal(StripeTelemetry.WebhookInvalidSignature, outcome);
    }

    [Fact]
    public void ASiteInTestMode_UsesItsOwnSecretOnly()
    {
        var options = new StripeOptions { IsLive = false, WebhookSecret = TestSecret };
        var (stripeEvent, _) = Verify(options, TestSecret, livemode: false);

        Assert.Equal(StripeConstants.ProcessorKey, CreateWebhookEndpoint.GetProcessorKey(stripeEvent, options));
        Assert.Equal(StripeTelemetry.WebhookNotConfigured, Verify(new StripeOptions(), TestSecret, livemode: false).Outcome);
    }

    [Fact]
    public async Task ARefund_GoesToTheTestAccount_AndNothingItIsBuiltOnComesFromTheSite()
    {
        // Arrange: the tenant offers no Stripe service, so a dependency that isn't built on the test keys fails here.
        using var handler = new StubHttpHandler((_, _) => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"id":"re_1","object":"refund","status":"succeeded","amount":1000,"currency":"usd"}""", Encoding.UTF8, "application/json"),
        });
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(factory => factory.CreateClient(StripeConstants.HttpClientName)).Returns(() => new HttpClient(handler, disposeHandler: false));
        var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddSingleton(clients.Object)
            .AddSingleton(Mock.Of<IPaymentRefundStore>())
            .AddSingleton(Mock.Of<IClock>())
            .AddSingleton(new UserManager<IUser>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null));
        await using var provider = services.BuildServiceProvider();

        // Act
        var result = await provider.CreateStripeTestProviders(new StripeOptions { ApiKey = "sk_test_refund" }).Payments.RefundAsync(new RefundPaymentContext
        {
            OriginalTransactionId = "pi_1",
            OriginalProviderReference = "pi_1",
            Amount = 10m,
            Currency = "USD",
            IdempotencyKey = "key-1",
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("re_1", result.ProviderRefundReference);
        Assert.All(handler.Requests, request => Assert.Equal("Bearer sk_test_refund", request.Authorization));
        Assert.NotEmpty(handler.Requests);
    }

    private static (global::Stripe.Event Event, string Outcome) Verify(StripeOptions options, string secret, bool livemode)
    {
        var json = $$"""{"id":"evt_1","object":"event","type":"payment_intent.succeeded","livemode":{{(livemode ? "true" : "false")}},"data":{"object":{"id":"pi_1","object":"payment_intent" } } }""";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{json}")));

        return CreateWebhookEndpoint.VerifyEvent(json, $"t={timestamp},v1={signature}", options, () => new StripeOptions { WebhookSecret = TestSecret }, NullLogger.Instance);
    }

    private static StripeTestCheckoutPaymentProvider CreateProvider(bool siteIsLive, string secretKey, string publishableKey)
        => new(CreateGateway(siteIsLive, secretKey, publishableKey), new PassThroughStringLocalizer<StripeTestCheckoutPaymentProvider>());

    private static StripeTestGateway CreateGateway(bool siteIsLive, string secretKey, string publishableKey)
        => new(
            Mock.Of<IOptionsMonitor<StripeOptions>>(monitor => monitor.CurrentValue == new StripeOptions { IsLive = siteIsLive, ApiKey = "sk_live" }),
            new StripeOptionsConfiguration(
                SiteServiceFactory.Create(new StripeSettings { IsLive = siteIsLive }),
                SecretServices.Create(new EphemeralDataProtectionProvider()),
                Options.Create(new StripeConfigurationOptions
                {
                    Live = new StripeConfigurationKeys { PublishableKey = "pk_live", SecretKey = "sk_live", WebhookSecret = LiveSecret },
                    Test = new StripeConfigurationKeys { PublishableKey = publishableKey, SecretKey = secretKey, WebhookSecret = TestSecret },
                }),
                NullLogger<StripeOptionsConfiguration>.Instance),
            _ => throw new InvalidOperationException("Describing the provider builds nothing."));
}
