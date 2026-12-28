using System.Security.Cryptography;
using CrestApps.OrchardCore.Core.Services;

namespace CrestApps.OrchardCore.Tests.Core;

/// <summary>
/// Fingerprints are stored and compared later, so the bytes they cover never change.
/// </summary>
public sealed class JsonFingerprintTests
{
    [Fact]
    public void Compute_IsTheHashOfTheJsonInTheOrderItIsWritten()
    {
        // Arrange
        var expected = Convert.ToHexStringLower(SHA256.HashData("""{"Name":"Offer","Total":12.50,"Note":null}"""u8));

        // Act
        var fingerprint = JsonFingerprint.Compute(new { Name = "Offer", Total = 12.50m, Note = (string)null });

        // Assert
        Assert.Equal(expected, fingerprint);
    }
}
