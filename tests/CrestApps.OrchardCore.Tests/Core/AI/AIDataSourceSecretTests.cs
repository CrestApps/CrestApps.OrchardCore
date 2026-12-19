using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Core.AI;

/// <summary>
/// Covers how the credential of an AI data source is read.
/// </summary>
public sealed class AIDataSourceSecretTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    [Fact]
    public async Task ReadCredentialAsync_ReadsTheReferencedSecret_AndNeverTheValueStoredBefore()
    {
        await _secrets.SaveSecretAsync("Search.ApiKey", new TextSecret { Text = "secret-key" });

        var dataSource = new AIDataSource();
        dataSource.SetSecretName("ApiKey", "Search.ApiKey");

        var oldValue = _protection.CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose).Protect("old-key");

        Assert.Equal("secret-key", await ReadAsync(dataSource, oldValue));

        await _secrets.RemoveSecretAsync("Search.ApiKey");

        Assert.Null(await ReadAsync(dataSource, oldValue));
    }

    [Fact]
    public async Task ReadCredentialAsync_WithoutASecret_ReadsTheStoredValue()
    {
        var value = _protection.CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose).Protect("stored-key");

        Assert.Equal("stored-key", await ReadAsync(new AIDataSource(), value));
        Assert.Equal("clear-text-key", await ReadAsync(new AIDataSource(), "clear-text-key"));
    }

    private Task<string> ReadAsync(AIDataSource dataSource, string storedValue)
        => dataSource.ReadCredentialAsync(SecretServices.Create(_protection, _secrets), "ApiKey", storedValue, NullLogger.Instance);
}
