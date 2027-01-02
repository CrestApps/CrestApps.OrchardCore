using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

public sealed class SoldSiteAddressHoldServiceTests
{
    private static readonly DateTime _now = new(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc);

    private readonly SoldSiteAddressHolds _document = new();

    [Fact]
    public void AnAddress_IsHeldByOneCheckoutAtATime()
    {
        Assert.True(TryHold("first", "ann", ["riverside"]));
        Assert.False(TryHold("second", "bob", ["RIVERSIDE"]));
        Assert.False(TryHold("third", null, ["other", "riverside"]));
        Assert.True(TryHold("fourth", "bob", ["hillside"]));
    }

    [Fact]
    public void TheSameBuyer_CanPayInAnotherCheckout()
    {
        Assert.True(TryHold("first", "ann", ["riverside"]));
        Assert.True(TryHold("first", "ann", ["riverside"]));
        Assert.True(TryHold("second", "ann", ["riverside"]));
    }

    [Fact]
    public void TwoGuests_AreNotTheSameBuyer()
    {
        Assert.True(TryHold("first", null, ["riverside"]));
        Assert.False(TryHold("second", null, ["riverside"]));
    }

    [Fact]
    public void AnotherAddressInTheSameCheckout_FreesTheFirstOne()
    {
        Assert.True(TryHold("first", "ann", ["riverside"]));
        Assert.True(TryHold("first", "ann", ["hillside"]));
        Assert.True(TryHold("second", "bob", ["riverside"]));
    }

    [Fact]
    public void AnAbandonedPayment_GivesTheAddressBack()
    {
        Assert.True(TryHold("first", "ann", ["riverside"]));
        Assert.False(TryHold("second", "bob", ["riverside"], _now.AddMinutes(29)));
        Assert.True(TryHold("second", "bob", ["riverside"], _now.AddMinutes(30)));
        Assert.Equal("second", Assert.Single(_document.Holds).Key);
    }

    private bool TryHold(string sessionId, string ownerId, string[] addresses, DateTime? now = null)
        => SoldSiteAddressHoldService.TryHold(_document, sessionId, ownerId, addresses, now ?? _now);
}
