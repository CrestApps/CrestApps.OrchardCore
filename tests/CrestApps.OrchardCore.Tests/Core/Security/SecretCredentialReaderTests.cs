using System.Security.Cryptography;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// Covers the credentials CrestApps.Core asks the site for: the secret a record references, or else its stored value.
/// </summary>
public sealed class SecretCredentialReaderTests
{
    private const string Purpose = "Tests.Credential";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    [Fact]
    public async Task ReadAsync_ReferencedSecret_WinsOverTheStoredValue()
    {
        await _secrets.SaveSecretAsync("Mcp.ApiKey", new TextSecret { Text = "from-secret" });

        Assert.Equal("from-secret", await CreateReader(_secrets).ReadAsync(CreateContext("Mcp.ApiKey", Protect("stored")), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAsync_WithoutAReferenceOrARecord_ReadsTheStoredValue()
    {
        var reader = CreateReader(_secrets);

        Assert.Equal("stored", await reader.ReadAsync(CreateContext(null, Protect("stored")), TestContext.Current.CancellationToken));
        Assert.Equal("stored", await reader.ReadAsync(new CredentialContext(null, "ApiKey", Protect("stored"), Purpose), TestContext.Current.CancellationToken));
        Assert.Null(await reader.ReadAsync(CreateContext(null, null), TestContext.Current.CancellationToken));
    }

    // CrestApps.Core uses the stored value as it is after a CredentialDecryptionException, so a missing secret must throw
    // something else: the person who chose a secret did not mean the old value.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadAsync_SecretThatCantBeRead_ThrowsAndNeverFallsBackToTheStoredValue(bool secretsFeature)
    {
        var reader = CreateReader(secretsFeature ? _secrets : null);

        var exception = await Assert.ThrowsAnyAsync<CryptographicException>(async () => await reader.ReadAsync(CreateContext("Deleted", Protect("stored")), TestContext.Current.CancellationToken));

        Assert.IsNotType<CredentialDecryptionException>(exception);
    }

    [Fact]
    public async Task ReadAsync_ValueStoredUnprotected_SaysSo()
        => await Assert.ThrowsAsync<CredentialDecryptionException>(async () => await CreateReader(null).ReadAsync(CreateContext(null, "clear-text"), TestContext.Current.CancellationToken));

    [Fact]
    public void IsReferenceProperty_OnlyForTheNamesOfSecrets()
    {
        var reader = CreateReader(null);

        Assert.True(reader.IsReferenceProperty(nameof(SecretReferences)));
        Assert.False(reader.IsReferenceProperty("ApiKey"));
    }

    private SecretCredentialReader CreateReader(ISecretManager secrets)
        => new(SecretServices.Create(_protection, secrets), _protection, NullLogger<SecretCredentialReader>.Instance);

    private static CredentialContext CreateContext(string secretName, string storedValue)
    {
        var connection = new McpConnection();
        connection.SetSecretName("ApiKey", secretName);

        return new CredentialContext(connection, "ApiKey", storedValue, Purpose);
    }

    private string Protect(string value)
        => _protection.CreateProtector(Purpose).Protect(value);
}
