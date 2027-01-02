using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// The signed page where a subscriber changes their card: which subscriptions have one, how long its link works, and what it
/// asks the payment provider for.
/// </summary>
public sealed class SubscriptionCardServiceTests
{
    private static readonly DateTime _now = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<ISubscriptionManager> _subscriptions = new();
    private readonly Mock<ISubscriptionLifecycleService> _lifecycle = new();
    private readonly Mock<ICheckoutRecurringPaymentMethodProvider> _provider = new();
    private readonly TestClock _clock = new(_now);

    public SubscriptionCardServiceTests()
    {
        _provider.Setup(provider => provider.Key).Returns("Stripe");
    }

    [Theory]
    [InlineData(SubscriptionStatus.Active, "stripe", "sub_1", true)]
    [InlineData(SubscriptionStatus.Trialing, "Stripe", "sub_1", true)]
    [InlineData(SubscriptionStatus.PastDue, "Stripe", "sub_1", true)]
    [InlineData(SubscriptionStatus.Paused, "Stripe", "sub_1", false)]
    [InlineData(SubscriptionStatus.Canceled, "Stripe", "sub_1", false)]
    [InlineData(SubscriptionStatus.Expired, "Stripe", "sub_1", false)]
    [InlineData(SubscriptionStatus.Active, "PayLater", "sub_1", false)]
    [InlineData(SubscriptionStatus.Active, "Stripe", null, false)]
    public void CanChange_OnlyWhatAProviderBills(SubscriptionStatus status, string providerKey, string providerSubscriptionId, bool expected)
    {
        // Arrange
        var subscription = Create(status);
        subscription.ProviderKey = providerKey;
        subscription.ProviderSubscriptionId = providerSubscriptionId;

        // Act and assert
        Assert.Equal(expected, CreateService().CanChange(subscription));
    }

    [Fact]
    public void CanChange_WhatEndedForWantOfAPayment_UntilItIsCanceled()
    {
        // Arrange
        var subscription = Create(SubscriptionStatus.Expired);
        subscription.PastDueSinceUtc = _now.AddDays(-8);

        // Act and assert
        Assert.True(CreateService().CanChange(subscription));
        subscription.CanceledUtc = _now;
        Assert.False(CreateService().CanChange(subscription));
    }

    [Theory]
    [InlineData(29, true)]
    [InlineData(31, false)]
    public async Task ALink_WorksForThirtyDays(int days, bool works)
    {
        // Arrange
        var service = CreateService();
        var subscription = Create(SubscriptionStatus.Active);
        _subscriptions.Setup(manager => manager.FindByIdAsync("sub-1", It.IsAny<CancellationToken>())).Returns(new ValueTask<Subscription>(subscription));
        var token = service.CreateToken(subscription);

        // Act
        _clock.UtcNow = _now.AddDays(days);

        // Assert
        Assert.Equal(works ? subscription : null, await service.FindAsync(token, TestContext.Current.CancellationToken));
        Assert.Null(await service.FindAsync(token + "x", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(SubscriptionStatus.Active, false)]
    [InlineData(SubscriptionStatus.PastDue, true)]
    public async Task ChangingTheCard_PaysARenewalOnlyWhenOneIsOwed(SubscriptionStatus status, bool owed)
    {
        // Arrange
        RecurringPaymentMethodContext asked = null;
        _provider
            .Setup(provider => provider.BeginPaymentMethodChangeAsync(It.IsAny<RecurringPaymentMethodContext>(), It.IsAny<CancellationToken>()))
            .Callback((RecurringPaymentMethodContext context, CancellationToken _) => asked = context)
            .ReturnsAsync((RecurringPaymentMethodContext context, CancellationToken _) => RecurringPaymentMethodResult.Changed(
                context.UnpaidPeriodStartUtc is { } start ? new RecurringCyclePayment(start, null, context.Amount, "pay_1") : null));

        // Act
        var result = await CreateService().BeginAsync(Create(status), "https://shop.test/done", "https://shop.test/card", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(("sub_1", 22m, "USD", owed ? _now : (DateTime?)null), (asked.ProviderSubscriptionId, asked.Amount, asked.Currency, asked.UnpaidPeriodStartUtc));
        _lifecycle.Verify(
            service => service.RecordRenewalAsync("sub-1", _now, It.Is<SubscriptionRenewalContext>(context => context.AmountPaid == 22m && context.TransactionId == "pay_1"), It.IsAny<CancellationToken>()),
            owed ? Times.Once : Times.Never);
    }

    private SubscriptionCardService CreateService()
        => new(
            _subscriptions.Object,
            _lifecycle.Object,
            [_provider.Object],
            new SignedTokenService(_protection, _clock),
            new SiteUrlGenerator(Mock.Of<ISiteService>(), new HttpContextAccessor(), Mock.Of<LinkGenerator>()));

    private readonly EphemeralDataProtectionProvider _protection = new();

    private static Subscription Create(SubscriptionStatus status)
        => new()
        {
            ItemId = "sub-1",
            OwnerId = "owner-1",
            ProviderKey = "Stripe",
            ProviderSubscriptionId = "sub_1",
            Status = status,
            Currency = "USD",
            Amount = 20m,
            TaxAmount = 2m,
            NextBillingUtc = _now,
            CurrentPeriodEndUtc = _now,
        };
}
