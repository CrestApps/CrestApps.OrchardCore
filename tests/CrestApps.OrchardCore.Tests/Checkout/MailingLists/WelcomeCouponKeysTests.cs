using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Tests.Checkout.MailingLists;

/// <summary>
/// The welcome coupon's idempotency key is the same for every alias of one mailbox and never uses the member id, so
/// unsubscribing and signing up again, or signing up with an alias, gets the code issued before and no second code.
/// </summary>
public sealed class WelcomeCouponKeysTests
{
    private static readonly IKeyedHasher _hasher = new FakeKeyedHasher(1);

    [Theory]
    [InlineData("ada.lovelace@gmail.com")]
    [InlineData("AdaLovelace@Gmail.com")]
    [InlineData("ada.lovelace+news@gmail.com")]
    [InlineData(" adalovelace@googlemail.com ")]
    public async Task BuildAsync_TheAliasesOfOneMailbox_GiveTheSameKey(string alias)
    {
        // Arrange
        var expected = await WelcomeCouponKeys.BuildAsync(_hasher, "list1", "adalovelace@gmail.com", TestContext.Current.CancellationToken);

        // Act
        var key = await WelcomeCouponKeys.BuildAsync(_hasher, "list1", alias, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, key);
    }

    [Fact]
    public async Task BuildAsync_TheSameAddressAfterUnsubscribingAndSigningUpAgain_GivesTheSameKey()
    {
        // Arrange
        var first = await WelcomeCouponKeys.BuildAsync(_hasher, "list1", "grace@example.com", TestContext.Current.CancellationToken);

        // Act
        var again = await WelcomeCouponKeys.BuildAsync(_hasher, "list1", "Grace@Example.com", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(first, again);
    }

    [Fact]
    public async Task BuildAsync_AnotherList_OrAnotherTenantKey_GivesAnotherKey()
    {
        // Arrange
        var key = await WelcomeCouponKeys.BuildAsync(_hasher, "list1", "grace@example.com", TestContext.Current.CancellationToken);

        // Act
        var otherList = await WelcomeCouponKeys.BuildAsync(_hasher, "list2", "grace@example.com", TestContext.Current.CancellationToken);
        var otherTenant = await WelcomeCouponKeys.BuildAsync(new FakeKeyedHasher(2), "list1", "grace@example.com", TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(key, otherList);
        Assert.NotEqual(key, otherTenant);
    }

    [Fact]
    public async Task BuildAsync_NeverHoldsTheAddress_AndFitsTheCouponKeyLength()
    {
        // Act
        var key = await WelcomeCouponKeys.BuildAsync(_hasher, "01jlist00000000000000000ab", "grace@example.com", TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith(WelcomeCouponKeys.Prefix + "01jlist00000000000000000ab:", key, StringComparison.Ordinal);
        Assert.DoesNotContain("grace", key, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("example", key, StringComparison.OrdinalIgnoreCase);
        Assert.True(key.Length <= CheckoutConstants.MaxCouponIdempotencyKeyLength);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("")]
    [InlineData(null)]
    public async Task BuildAsync_AnEmptyAddress_GivesNoKey(string email)
    {
        // Act
        var key = await WelcomeCouponKeys.BuildAsync(_hasher, "list1", email, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(key);
    }

    /// <summary>
    /// An HMAC with a fixed key per tenant, as <see cref="IKeyedHasher"/> makes it.
    /// </summary>
    internal sealed class FakeKeyedHasher : IKeyedHasher
    {
        private readonly byte[] _key;

        public FakeKeyedHasher(byte seed)
        {
            _key = Enumerable.Range(seed, 32).Select(value => (byte)value).ToArray();
        }

        public Task<string> HashAsync(string purpose, string value, CancellationToken cancellationToken = default)
            => Task.FromResult(string.IsNullOrEmpty(value)
                ? null
                : Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose + "\n" + value))));

        public Task EnsureKeyAsync(CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
