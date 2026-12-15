using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// An address kept encrypted that can no longer be decrypted, because the Data Protection keys that encrypted it are gone,
/// is kept as it is when the setting moves to another way of keeping addresses: only Disabled clears it.
/// </summary>
public sealed class MailingListConsentAddressesConvertTests
{
    [Theory]
    [InlineData(RemoteAddressStorageMode.Hashed)]
    [InlineData(RemoteAddressStorageMode.PlainText)]
    public void Convert_AnEncryptedAddressThatCanNoLongerBeDecrypted_IsKept(RemoteAddressStorageMode mode)
    {
        // Arrange
        var lost = Lost();

        // Act
        var converted = ConsentAddressesDoubles.Create(mode).Convert(lost, mode);

        // Assert
        Assert.Same(lost, converted);
    }

    [Fact]
    public void Convert_AnEncryptedAddressThatCanNoLongerBeDecrypted_IsClearedByDisabled()
    {
        // Act
        var converted = ConsentAddressesDoubles.Create(RemoteAddressStorageMode.Disabled).Convert(Lost(), RemoteAddressStorageMode.Disabled);

        // Assert
        Assert.Null(converted);
    }

    [Fact]
    public void Convert_AnEncryptedAddressThatCanBeDecrypted_IsKeptTheNewWay()
    {
        // Arrange
        var addresses = ConsentAddressesDoubles.Create(RemoteAddressStorageMode.Encrypted);
        var encrypted = addresses.Convert(new StoredRemoteAddress { Mode = RemoteAddressStorageMode.PlainText, Value = "203.0.113.5" }, RemoteAddressStorageMode.Encrypted);

        // Act
        var plain = addresses.Convert(encrypted, RemoteAddressStorageMode.PlainText);

        // Assert
        Assert.Equal(RemoteAddressStorageMode.PlainText, plain.Mode);
        Assert.Equal("203.0.113.5", plain.Value);
    }

    // Encrypted for another purpose, so it can't be decrypted for mailing lists: as after the keys were lost.
    private static StoredRemoteAddress Lost()
        => ConsentAddressesDoubles.Protector().Store("another-purpose", "203.0.113.5", RemoteAddressStorageMode.Encrypted);
}
