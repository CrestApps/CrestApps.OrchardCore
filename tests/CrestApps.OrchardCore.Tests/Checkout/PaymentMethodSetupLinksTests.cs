using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The link a person comes back with from a payment provider's page adds one payment method, for the party and by the person
/// who began it: opened again, it must not bring back a payment method removed since.
/// </summary>
public sealed class PaymentMethodSetupLinksTests
{
    private static readonly PartyRef _account = new(PartyKinds.Account, "account-1");

    private readonly EphemeralDataProtectionProvider _dataProtection = new();
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));

    [Fact]
    public async Task ALink_IsFinishedOnce()
    {
        // Arrange
        var links = new PaymentMethodSetupLinks(_dataProtection, _cache);
        var state = links.Create(_account, "stripe", "admin-1");
        var other = links.Read(links.Create(_account, "stripe", "admin-1"), _account, "admin-1");

        // Act
        var setup = links.Read(state, _account, "admin-1");
        var before = await links.IsFinishedAsync(setup, TestContext.Current.CancellationToken);
        await links.FinishAsync(setup, TestContext.Current.CancellationToken);

        // Assert: another request reads the same link as finished, and a new setup is not.
        var again = new PaymentMethodSetupLinks(_dataProtection, _cache);
        Assert.Equal("stripe", setup.ProviderKey);
        Assert.False(before);
        Assert.True(await again.IsFinishedAsync(again.Read(state, _account, "admin-1"), TestContext.Current.CancellationToken));
        Assert.False(await again.IsFinishedAsync(other, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(PartyKinds.Account, "account-2", "admin-1")]
    [InlineData(PartyKinds.User, "account-1", "admin-1")]
    [InlineData(PartyKinds.Account, "account-1", "admin-2")]
    public void ALink_IsRefused_ForAnotherPartyOrPerson(string kind, string id, string userId)
    {
        // Arrange
        var links = new PaymentMethodSetupLinks(_dataProtection, _cache);
        var state = links.Create(_account, "stripe", "admin-1");

        // Act and assert
        Assert.Null(links.Read(state, new PartyRef(kind, id), userId));
    }

    [Fact]
    public void ALink_IsRefused_WhenItExpiredOrWasChanged()
    {
        // Arrange
        var links = new PaymentMethodSetupLinks(_dataProtection, _cache);
        var expired = _dataProtection
            .CreateProtector("CrestApps.Checkout.PaymentMethodSetup")
            .ToTimeLimitedDataProtector()
            .Protect("setup-1\nAccount\naccount-1\nstripe\nadmin-1", DateTimeOffset.UtcNow.AddMinutes(-1));

        // Act and assert
        Assert.Null(links.Read(expired, _account, "admin-1"));
        Assert.Null(links.Read(links.Create(_account, "stripe", "admin-1") + "x", _account, "admin-1"));
        Assert.Null(links.Read(null, _account, "admin-1"));
    }
}
