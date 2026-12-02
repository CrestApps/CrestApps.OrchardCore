using CrestApps.OrchardCore.Emails;

namespace CrestApps.OrchardCore.Tests.Abstractions;

/// <summary>
/// The forms an address arrives in from a message, a provider or a CRM field: a display name, a <c>mailto:</c> link,
/// stray angle brackets, and the quoted forms a sender could use to pose as another address.
/// </summary>
public sealed class EmailAddressesReceivedFormsTests
{
    [Theory]
    [InlineData("ann@example.com", "ann@example.com")]
    [InlineData("  Ann@Example.COM ", "ann@example.com")]
    [InlineData("mailto:Ann@Example.com", "ann@example.com")]
    [InlineData("mailto:ann@example.com?subject=Hello", "ann@example.com")]
    [InlineData("\"Ann Lee\" <Ann@Example.com>", "ann@example.com")]
    [InlineData("Ann Lee <ann@example.com>", "ann@example.com")]
    [InlineData("<ann@example.com>", "ann@example.com")]
    [InlineData("<ann@example.com", "ann@example.com")]
    [InlineData("ann@example.com>", "ann@example.com")]
    [InlineData("ann+orders@example.com", "ann+orders@example.com")]
    public void Normalize_EverySpellingOfOneAddress_MeetsInTheSameCanonicalForm(string address, string expected)
    {
        // Act
        var normalized = EmailAddresses.Normalize(address);

        // Assert
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("\"<jane@bigcorp.com>\"@attacker.com")]
    [InlineData("\"Jane\" <\"<jane@bigcorp.com>\"@attacker.com>")]
    public void Normalize_AngleBracketsInAQuotedLocalPart_AreNotTakenForTheAddress(string address)
    {
        // Act
        var normalized = EmailAddresses.Normalize(address);

        // Assert: the address is the attacker's own, never the one dressed up inside it.
        Assert.NotEqual("jane@bigcorp.com", normalized);
        Assert.EndsWith("@attacker.com", normalized);
    }

    [Theory]
    [InlineData("\"jane@bigcorp.com\"", "\"jane@bigcorp.com\"")]
    [InlineData("'jane@bigcorp.com'", "'jane@bigcorp.com'")]
    [InlineData("\"a\"@\"b.com\"", "\"a\"@\"b.com\"")]
    public void Normalize_QuotesAroundTheAddress_AreKept(string address, string expected)
    {
        // Act
        var normalized = EmailAddresses.Normalize(address);

        // Assert: a quoted address is not the bare one to any mail system, so it never turns into it here.
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<>")]
    public void Normalize_WhenTheAddressIsEmpty_ReturnsNull(string address)
    {
        // Act & Assert
        Assert.Null(EmailAddresses.Normalize(address));
    }

    [Fact]
    public void Normalize_IsIdempotent()
    {
        // Arrange
        var once = EmailAddresses.Normalize("\"Ann\" <Ann@Example.com>");

        // Act
        var twice = EmailAddresses.Normalize(once);

        // Assert
        Assert.Equal(once, twice);
    }

    [Theory]
    [InlineData("ann@example.com", true)]
    [InlineData("Ann Lee <ann@example.co.uk>", true)]
    [InlineData("ann@localhost", false)]
    [InlineData("ann.example.com", false)]
    [InlineData("ann@@example.com", false)]
    [InlineData("@example.com", false)]
    [InlineData("ann@", false)]
    [InlineData("ann@example..com", false)]
    [InlineData("ann smith@example.com", false)]
    [InlineData("\"<jane@bigcorp.com>\"@attacker.com", false)]
    [InlineData("\"Jane\" <\"<jane@bigcorp.com>\"@attacker.com>", false)]
    [InlineData("\"ann\"@example.com", false)]
    [InlineData("\"jane@bigcorp.com\"", false)]
    [InlineData("'jane@bigcorp.com'", false)]
    [InlineData("'jane@bigcorp.com", false)]
    [InlineData("jane@bigcorp.com'", false)]
    [InlineData("jane@big_corp.com", false)]
    [InlineData("o'brien@example.com", true)]
    [InlineData("ann@xn--bcher-kva.example", true)]
    [InlineData("", false)]
    public void IsValid_AcceptsAddressesAndRefusesEverythingElse(string address, bool expected)
    {
        // Act & Assert
        Assert.Equal(expected, EmailAddresses.IsUsable(address));
    }
}
