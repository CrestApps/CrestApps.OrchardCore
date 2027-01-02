using System.Security.Claims;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// Issue 1853: a test provider can run beside the live ones on a store that takes real orders, and only people with the
/// 'Use test payment providers' permission are offered it or can pay with it.
/// </summary>
public sealed class TestPaymentProviderAccessTests
{
    private static readonly FakeCheckoutPaymentProvider _live = new("live", _ => null);
    private static readonly FakeCheckoutPaymentProvider _test = Restricted("live-test");

    [Theory]
    [InlineData(true, new[] { "live-test", "live" })]
    [InlineData(false, new[] { "live" })]
    public async Task GetAvailable_KeepsARestrictedProvider_OnlyForSomeoneWhoMayUseIt(bool allowed, string[] expected)
    {
        var available = await CheckoutPaymentMethodSelector.GetAvailableAsync([_test, _live], new CheckoutSession(), Access(allowed), TestContext.Current.CancellationToken);

        Assert.Equal(expected, available.Select(provider => provider.Key));
    }

    [Fact]
    public void GetEligible_NeverLetsARestrictedProvider_PayOffARealDebt()
    {
        Assert.Equal([_live], CheckoutPaymentMethodSelector.GetEligible([_test, _live], [CheckoutObligations.OneTime], settlesExistingBalance: true));
        Assert.Equal([_test, _live], CheckoutPaymentMethodSelector.GetEligible([_test, _live], [CheckoutObligations.OneTime]));
    }

    [Theory]
    [InlineData("live-test", true)]
    [InlineData("live", false)]
    [InlineData("gone", false)]
    public void ACompletedCheckout_KnowsItWasPaidWithARestrictedProvider(string providerKey, bool expected)
    {
        var session = new CheckoutSession();
        session.Put(new PaymentsMetadata { Payments = new() { ["one-time"] = new() { GatewayId = providerKey } } });

        Assert.Equal(expected, CheckoutTestPayments.IsTestPayment(session, new CheckoutPaymentProviderResolver([_live, _test])));
    }

    [Theory]
    [InlineData("Stripe", GatewayMode.Live, false)]
    [InlineData("Stripe", GatewayMode.Testing, true)]
    [InlineData("StripeTest", GatewayMode.Testing, true)]
    [InlineData(null, GatewayMode.Live, true)]
    public void ATestEvent_IsNeverAboutALiveRecordOfAnotherProvider(string providerKey, GatewayMode gatewayMode, bool expected)
        => Assert.Equal(expected, new PaymentFailedContext { GatewayId = "StripeTest", GatewayMode = GatewayMode.Testing }.IsAbout(providerKey, gatewayMode));

    [Theory]
    [InlineData(null)]
    [InlineData("live-test")]
    public void ResolveDefault_NeverPreselectsARestrictedProvider_BesideAnother(string configuredDefault)
        => Assert.Equal("live", CheckoutPaymentMethodSelector.ResolveDefault([_test, _live], configuredDefault));

    [Fact]
    public void ResolveDefault_PreselectsARestrictedProvider_WhenItIsAllThereIs()
        => Assert.Equal("live-test", CheckoutPaymentMethodSelector.ResolveDefault([_test], "live"));

    [Theory]
    [InlineData("live-test", false, true)]
    [InlineData("live-test", true, false)]
    [InlineData("live", false, false)]
    [InlineData("unknown", false, false)]
    public async Task TheGate_RefusesARestrictedProvider_ToAnyoneElse(string providerKey, bool allowed, bool refused)
    {
        var gate = new TestPaymentAccessGate(new CheckoutPaymentProviderResolver([_live, _test]), Access(allowed), new PassThroughStringLocalizer<TestPaymentAccessGate>());
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(new CheckoutSession()), providerKey);

        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        Assert.Equal(refused, context.IsRefused);
    }

    [Fact]
    public async Task Access_NeedsThePermission()
    {
        var staff = TestSecurity.User("staff");

        Assert.True(await CreateAccess(staff, granted: true).IsAllowedAsync(TestContext.Current.CancellationToken));
        Assert.False(await CreateAccess(staff, granted: false).IsAllowedAsync(TestContext.Current.CancellationToken));
        Assert.False(await CreateAccess(new ClaimsPrincipal(new ClaimsIdentity()), granted: true).IsAllowedAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Access_OutsideARequest_IsRefused()
        => Assert.False(await new TestPaymentAccess(new HttpContextAccessor(), TestSecurity.Granting(CheckoutPermissions.UseTestPaymentProviders)).IsAllowedAsync(TestContext.Current.CancellationToken));

    private static TestPaymentAccess CreateAccess(ClaimsPrincipal user, bool granted)
        => new(
            Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext { User = user }),
            granted ? TestSecurity.Granting(CheckoutPermissions.UseTestPaymentProviders) : TestSecurity.Granting());

    private static ITestPaymentAccess Access(bool allowed)
        => Mock.Of<ITestPaymentAccess>(access => access.IsAllowedAsync(It.IsAny<CancellationToken>()) == Task.FromResult(allowed));

    private static FakeCheckoutPaymentProvider Restricted(string key)
    {
        var provider = new FakeCheckoutPaymentProvider(key, _ => null);

        provider.Capabilities.GatewayMode = GatewayMode.Testing;
        provider.Capabilities.RequiresTestPaymentAccess = true;

        return provider;
    }
}
