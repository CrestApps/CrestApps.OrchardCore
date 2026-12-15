using CrestApps.Core.Security;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;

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
    public void Build_TheAliasesOfOneMailbox_GiveTheSameKey(string alias)
    {
        // Arrange
        var expected = WelcomeCouponKeys.Build(_hasher, "list1", "adalovelace@gmail.com");

        // Act
        var key = WelcomeCouponKeys.Build(_hasher, "list1", alias);

        // Assert
        Assert.Equal(expected, key);
    }

    [Fact]
    public void Build_TheSameAddressAfterUnsubscribingAndSigningUpAgain_GivesTheSameKey()
    {
        // Arrange
        var first = WelcomeCouponKeys.Build(_hasher, "list1", "grace@example.com");

        // Act
        var again = WelcomeCouponKeys.Build(_hasher, "list1", "Grace@Example.com");

        // Assert
        Assert.Equal(first, again);
    }

    [Fact]
    public void Build_AnotherList_OrAnotherTenantKey_GivesAnotherKey()
    {
        // Arrange
        var key = WelcomeCouponKeys.Build(_hasher, "list1", "grace@example.com");

        // Act
        var otherList = WelcomeCouponKeys.Build(_hasher, "list2", "grace@example.com");
        var otherTenant = WelcomeCouponKeys.Build(new FakeKeyedHasher(2), "list1", "grace@example.com");

        // Assert
        Assert.NotEqual(key, otherList);
        Assert.NotEqual(key, otherTenant);
    }

    [Fact]
    public void Build_NeverHoldsTheAddress_AndFitsTheCouponKeyLength()
    {
        // Act
        var key = WelcomeCouponKeys.Build(_hasher, "01jlist00000000000000000ab", "grace@example.com");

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
    public void Build_AnEmptyAddress_GivesNoKey(string email)
    {
        // Act
        var key = WelcomeCouponKeys.Build(_hasher, "list1", email);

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

        public string Hash(string purpose, string value)
            => string.IsNullOrEmpty(value)
                ? null
                : Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose + "\n" + value)));

        public Task EnsureKeyAsync(CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
