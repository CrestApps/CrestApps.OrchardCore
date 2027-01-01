using System.Security.Claims;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Mcp;

public sealed class McpApiKeyAuthenticationHandlerTests
{
    private const string ValidApiKey = "test-api-key-12345";

    // ───────────────────────────────────────────────────────────────
    // Non-ApiKey authentication type — handler should not participate
    // ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(McpServerAuthenticationType.None)]
    [InlineData(McpServerAuthenticationType.OpenId)]
    public async Task NonApiKeyMode_ReturnsNoResult(McpServerAuthenticationType authType)
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = authType, ApiKey = ValidApiKey },
            $"Bearer {ValidApiKey}");

        Assert.False(result.Succeeded);
        Assert.True(result.None);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — server API key not configured
    // ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ApiKeyMode_ServerKeyNotConfigured_ReturnsFail(string serverApiKey)
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = serverApiKey },
            $"Bearer some-key");

        Assert.False(result.Succeeded);
        Assert.False(result.None);
        Assert.Contains("not configured", result.Failure.Message);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — no Authorization header
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_NoAuthorizationHeader_ReturnsNoResult()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            authorizationHeader: null);

        Assert.False(result.Succeeded);
        Assert.True(result.None);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — empty Authorization header
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_EmptyAuthorizationHeader_ReturnsNoResult()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            authorizationHeader: "");

        Assert.False(result.Succeeded);
        Assert.True(result.None);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — successful authentication with various prefixes
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_BearerPrefix_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"Bearer {ValidApiKey}");

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    [Fact]
    public async Task ApiKeyMode_ApiKeyPrefix_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"ApiKey {ValidApiKey}");

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    [Fact]
    public async Task ApiKeyMode_RawKey_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            ValidApiKey);

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    [Fact]
    public async Task ApiKeyMode_BearerPrefixCaseInsensitive_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"bearer {ValidApiKey}");

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    [Fact]
    public async Task ApiKeyMode_ApiKeyPrefixCaseInsensitive_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"apikey {ValidApiKey}");

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — wrong key
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_WrongKey_ReturnsFail()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            "Bearer wrong-key");

        Assert.False(result.Succeeded);
        Assert.False(result.None);
        Assert.Contains("Invalid", result.Failure.Message);
    }

    [Fact]
    public async Task ApiKeyMode_SimilarButDifferentKey_ReturnsFail()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"Bearer {ValidApiKey}x");

        Assert.False(result.Succeeded);
        Assert.False(result.None);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — empty key after prefix
    // ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Bearer ")]
    [InlineData("ApiKey ")]
    [InlineData("Bearer  ")]
    public async Task ApiKeyMode_EmptyKeyAfterPrefix_ReturnsNoResult(string header)
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            header);

        Assert.False(result.Succeeded);
        Assert.True(result.None);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — key comparison is case-sensitive
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_KeyIsCaseSensitive_ReturnsFail()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = "AbCdEf" },
            "Bearer abcdef");

        Assert.False(result.Succeeded);
        Assert.False(result.None);
    }

    // ───────────────────────────────────────────────────────────────
    // Successful ticket claims validation
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_SuccessfulAuth_HasCorrectAuthenticationScheme()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"Bearer {ValidApiKey}");

        Assert.True(result.Succeeded);
        Assert.Equal(McpApiKeyAuthenticationDefaults.AuthenticationScheme, result.Ticket.AuthenticationScheme);
        Assert.Equal(McpApiKeyAuthenticationDefaults.AuthenticationScheme, result.Principal.Identity.AuthenticationType);
    }

    [Fact]
    public async Task ApiKeyMode_SuccessfulAuth_HasNameIdentifierClaim()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = ValidApiKey },
            $"Bearer {ValidApiKey}");

        Assert.True(result.Succeeded);

        var nameIdClaim = result.Principal.FindFirst(ClaimTypes.NameIdentifier);
        Assert.NotNull(nameIdClaim);
        Assert.NotEmpty(nameIdClaim.Value);
    }

    // ───────────────────────────────────────────────────────────────
    // ApiKey mode — the key is kept in an Orchard Core secret
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_KeyInASecret_FollowsTheSecret()
    {
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("McpServer.ApiKey", new TextSecret { Text = "first-key" });

        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "first-key"));

        // Changed: the old key stops working at once, without saving the settings again.
        await secrets.SaveSecretAsync("McpServer.ApiKey", new TextSecret { Text = "second-key" });

        Assert.False((await AuthenticateWithSecretAsync(secrets, "first-key")).Succeeded);
        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "second-key"));

        // Deleted: nothing signs in, not even with the key the settings held before the secret.
        await secrets.RemoveSecretAsync("McpServer.ApiKey");

        Assert.Contains("not configured", (await AuthenticateWithSecretAsync(secrets, "second-key")).Failure.Message, StringComparison.Ordinal);
        Assert.Contains("not configured", (await AuthenticateWithSecretAsync(secrets, "old-key")).Failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApiKeyMode_KeyInASecret_CallWithoutAKey_DoesNotReadTheSecret()
    {
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("McpServer.ApiKey", new TextSecret { Text = "secret-key" });

        // An anonymous call must not set off a read of the secret store, such as a call to an Azure Key Vault.
        var result = await AuthenticateWithSecretAsync(secrets, presentedKey: null);

        Assert.True(result.None);
        Assert.Equal(0, secrets.Reads);

        // A call that presents a key reads the secret, so the count above does follow the reads.
        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "secret-key"));
        Assert.True(secrets.Reads > 0);
    }

    // Anyone can send a key, even a wrong one. Read for each of those calls, the key would make each a request to the
    // secret store, so it is read again only after a few seconds.
    [Fact]
    public async Task ApiKeyMode_KeyInASecret_IsReadAgainOnlyAfterItsLifetime()
    {
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("McpServer.ApiKey", new TextSecret { Text = "first-key" });
        var clock = new MutableClock();
        var cache = new McpServerApiKeyCache(clock);

        Assert.False((await AuthenticateWithSecretAsync(secrets, "wrong-key", cache)).Succeeded);
        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "first-key", cache));
        Assert.Equal(1, secrets.Reads);

        // Changed: the old key works until the one read before is older than the lifetime.
        await secrets.SaveSecretAsync("McpServer.ApiKey", new TextSecret { Text = "second-key" });
        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "first-key", cache));

        clock.UtcNow += McpServerApiKeyCache.Lifetime;

        Assert.False((await AuthenticateWithSecretAsync(secrets, "first-key", cache)).Succeeded);
        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "second-key", cache));
        Assert.Equal(2, secrets.Reads);

        // Deleted: once the lifetime is over, nothing signs in, and the missing secret too is read only once a lifetime.
        await secrets.RemoveSecretAsync("McpServer.ApiKey");
        clock.UtcNow += McpServerApiKeyCache.Lifetime;

        Assert.Contains("not configured", (await AuthenticateWithSecretAsync(secrets, "second-key", cache)).Failure.Message, StringComparison.Ordinal);
        Assert.Contains("not configured", (await AuthenticateWithSecretAsync(secrets, "second-key", cache)).Failure.Message, StringComparison.Ordinal);
        Assert.Equal(3, secrets.Reads);
    }

    [Fact]
    public async Task ApiKeyMode_KeyInASecretWhileSecretsIsOff_SignsNobodyIn()
    {
        var result = await AuthenticateWithSecretAsync(secrets: null, "old-key");

        Assert.Contains("not configured", result.Failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApiKeyMode_KeyFromTheConfiguration_WinsOverTheSecret()
    {
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("McpServer.ApiKey", new TextSecret { Text = "secret-key" });

        AssertValidTicket(await AuthenticateWithSecretAsync(secrets, "configured-key", configuredKey: "configured-key"));
        Assert.False((await AuthenticateWithSecretAsync(secrets, "secret-key", configuredKey: "configured-key")).Succeeded);
    }

    // ───────────────────────────────────────────────────────────────
    // Helpers
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_StoredHash_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            $"Bearer {ValidApiKey}",
            settings: new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(ValidApiKey) });

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    [Fact]
    public async Task ApiKeyMode_StoredHash_WrongKey_ReturnsFail()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            "Bearer wrong-key",
            settings: new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(ValidApiKey) });

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Failure);
    }

    [Fact]
    public async Task ApiKeyMode_StoredHash_ThePresentedHashIsNotTheKey()
    {
        // Someone who read the stored hash can't sign in with it.
        var hash = AIApiKeys.Hash(ValidApiKey);

        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            $"Bearer {hash}",
            settings: new McpServerSettings { ApiKeyHash = hash });

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ApiKeyMode_KeyAnOlderVersionStoredInPlainText_StillSignsIn()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            $"Bearer {ValidApiKey}",
            settings: new McpServerSettings { ApiKey = ValidApiKey });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task ApiKeyMode_KeyFromTheShellConfiguration_WinsOverTheStoredHash()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = "configured-key" },
            $"Bearer {ValidApiKey}",
            settings: new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(ValidApiKey) });

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ApiKeyMode_KeyAnOlderVersionStoredWithSpaces_SignsInWithTheTrimmedKey()
    {
        // The site trims a key before hashing it, and the handler trims the presented key, so both sides agree.
        var settings = new McpServerSettings { ApiKey = $" {ValidApiKey} " };
        Protect(settings);

        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            $"Bearer  {ValidApiKey}  ",
            settings);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Protect_ReplacesAPlainKeyWithItsHash()
    {
        var settings = new McpServerSettings { ApiKey = $" {ValidApiKey} " };

        Assert.True(Protect(settings));
        Assert.Null(settings.ApiKey);
        Assert.Equal(AIApiKeys.Hash(ValidApiKey), settings.ApiKeyHash);
        Assert.False(Protect(settings));
    }

    /// <summary>
    /// Verifies that a plain key stored by an older version or a recipe is replaced by its hash in the site settings, and
    /// that settings already holding only a hash are not saved again.
    /// </summary>
    [Fact]
    public async Task ProtectStoredKeyAsync_SavesTheHashInPlaceOfAStoredPlainKey_Once()
    {
        // Arrange
        var site = new global::OrchardCore.Settings.SiteSettings();
        site.Put(new McpServerSettings { ApiKey = ValidApiKey });
        var siteService = new Moq.Mock<global::OrchardCore.Settings.ISiteService>();
        siteService.Setup(service => service.LoadSiteSettingsAsync()).Returns(Task.FromResult<global::OrchardCore.Settings.ISite>(site));

        // Act
        await McpServerApiKeys.ProtectStoredKeyAsync(siteService.Object, new EphemeralDataProtectionProvider(), NullLogger.Instance);
        await McpServerApiKeys.ProtectStoredKeyAsync(siteService.Object, new EphemeralDataProtectionProvider(), NullLogger.Instance);

        // Assert
        var stored = site.As<McpServerSettings>();
        Assert.Null(stored.ApiKey);
        Assert.Equal(AIApiKeys.Hash(ValidApiKey), stored.ApiKeyHash);
        siteService.Verify(service => service.UpdateSiteSettingsAsync(site), Moq.Times.Once());
    }

    /// <summary>
    /// A recipe may write the name of the settings in another letter case. A site that is being set up finds them by the exact
    /// name only, and still has them once afterward, with the hash.
    /// </summary>
    [Fact]
    public async Task ProtectStoredKeyAsync_FindsTheSettingsOfANewSite_InAnyLetterCase()
    {
        // Arrange
        var site = new global::OrchardCore.Settings.SiteSettings();
        site.Properties["mcpServerSettings"] = new System.Text.Json.Nodes.JsonObject { ["ApiKey"] = ValidApiKey };
        var siteService = new Moq.Mock<global::OrchardCore.Settings.ISiteService>();
        siteService.Setup(service => service.LoadSiteSettingsAsync()).Returns(Task.FromResult<global::OrchardCore.Settings.ISite>(site));

        // Act
        await McpServerApiKeys.ProtectStoredKeyAsync(siteService.Object, new EphemeralDataProtectionProvider(), NullLogger.Instance);

        // Assert
        Assert.Equal([nameof(McpServerSettings)], site.Properties.Select(property => property.Key));
        Assert.DoesNotContain(ValidApiKey, site.Properties.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(AIApiKeys.Hash(ValidApiKey), site.As<McpServerSettings>().ApiKeyHash);
        siteService.Verify(service => service.UpdateSiteSettingsAsync(site), Moq.Times.Once());
    }

    /// <summary>
    /// Verifies that both ways a plain key reaches the database outside the settings page, the upgrade of an older site
    /// and a recipe's Settings step, hash it: the migration and the recipe step each call the shared protect step.
    /// </summary>
    [Fact]
    public void TheMigrationAndTheRecipeStep_BothProtectAStoredPlainKey()
    {
        // Arrange
        var root = CrestApps.OrchardCore.Tests.Architecture.ProjectReferenceRulesTests.FindRepositoryRoot();
        var module = Path.Combine(root, "src", "Modules", "CrestApps.OrchardCore.AI.Mcp");

        // Act
        var migration = File.ReadAllText(Path.Combine(module, "Migrations", "McpServerApiKeyMigrations.cs"));
        var recipeStep = File.ReadAllText(Path.Combine(module, "Recipes", "McpServerSettingsStep.cs"));
        var startup = File.ReadAllText(Path.Combine(module, "Startup.cs"));
        var recipeStartup = File.ReadAllText(Path.Combine(module, "ServerSettingsRecipeStartup.cs"));

        // Assert
        Assert.Contains("McpServerApiKeys.ProtectStoredKeyAsync(", migration, StringComparison.Ordinal);
        Assert.Contains("McpServerApiKeys.ProtectStoredKeyAsync(", recipeStep, StringComparison.Ordinal);
        Assert.Contains("McpServerApiKeyMigrations", startup, StringComparison.Ordinal);
        Assert.Contains("McpServerSettingsStep", recipeStartup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a key an earlier version stored encrypted becomes the hash of the key, not of the encrypted text, and
    /// that the encrypted text, which others may read, never signs anyone in.
    /// </summary>
    [Fact]
    public async Task Protect_ReplacesAnEncryptedKeyWithTheHashOfTheKey()
    {
        // Arrange
        var dataProtectionProvider = new EphemeralDataProtectionProvider();
        var encrypted = dataProtectionProvider.ProtectSetting(McpServerSettings.ProtectionPurpose, ValidApiKey);
        var settings = new McpServerSettings { ApiKey = encrypted };
        var options = new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey };

        // Act
        var before = await AuthenticateAsync(options, $"Bearer {encrypted}", settings);
        var changed = McpServerApiKeys.Protect(settings, dataProtectionProvider, NullLogger.Instance);
        var withTheText = await AuthenticateAsync(options, $"Bearer {encrypted}", settings);
        var withTheKey = await AuthenticateAsync(options, $"Bearer {ValidApiKey}", settings);

        // Assert
        Assert.False(before.Succeeded);
        Assert.True(changed);
        Assert.Null(settings.ApiKey);
        Assert.Equal(AIApiKeys.Hash(ValidApiKey), settings.ApiKeyHash);
        Assert.False(withTheText.Succeeded);
        Assert.True(withTheKey.Succeeded);
    }

    [Fact]
    public void Protect_RemovesAnEncryptedKeyThatCannotBeRead()
    {
        var encrypted = new EphemeralDataProtectionProvider().ProtectSetting(McpServerSettings.ProtectionPurpose, ValidApiKey);
        var settings = new McpServerSettings { ApiKey = encrypted };

        Assert.True(Protect(settings));
        Assert.Null(settings.ApiKey);
        Assert.Null(settings.ApiKeyHash);
        Assert.False(McpServerApiKeys.HasKey(settings));
    }

    [Fact]
    public void Protect_WhenTheKeyIsInASecret_RemovesTheKeyLeftBehind()
    {
        var settings = new McpServerSettings { ApiKey = ValidApiKey, ApiKeySecretName = "McpServer.ApiKey" };

        Assert.True(Protect(settings));
        Assert.Null(settings.ApiKey);
        Assert.Null(settings.ApiKeyHash);
        Assert.True(McpServerApiKeys.HasKey(settings));
    }

    private static bool Protect(McpServerSettings settings)
        => McpServerApiKeys.Protect(settings, new EphemeralDataProtectionProvider(), NullLogger.Instance);

    private static Task<AuthenticateResult> AuthenticateWithSecretAsync(ISecretManager secrets, string presentedKey, string configuredKey = null)
        => AuthenticateWithSecretAsync(secrets, presentedKey, new McpServerApiKeyCache(new StubClock()), configuredKey);

    private static Task<AuthenticateResult> AuthenticateWithSecretAsync(ISecretManager secrets, string presentedKey, McpServerApiKeyCache cache, string configuredKey = null)
    {
        var dataProtectionProvider = new EphemeralDataProtectionProvider();

        return AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = configuredKey },
            presentedKey is null ? null : $"Bearer {presentedKey}",
            new McpServerSettings
            {
                ApiKey = dataProtectionProvider.ProtectSetting(McpServerSettings.ProtectionPurpose, "old-key"),
                ApiKeySecretName = "McpServer.ApiKey",
            },
            SecretServices.Create(dataProtectionProvider, secrets),
            cache);
    }

    private static void AssertValidTicket(AuthenticateResult result)
    {
        Assert.NotNull(result.Ticket);
        Assert.NotNull(result.Principal);
        Assert.True(result.Principal.Identity.IsAuthenticated);
        Assert.Equal(McpApiKeyAuthenticationDefaults.AuthenticationScheme, result.Ticket.AuthenticationScheme);
    }

    private static async Task<AuthenticateResult> AuthenticateAsync(
        McpServerOptions serverOptions,
        string authorizationHeader,
        McpServerSettings settings = null,
        IServiceProvider services = null,
        McpServerApiKeyCache cache = null)
    {
        var httpContext = new DefaultHttpContext { RequestServices = services };

        if (authorizationHeader != null)
        {
            httpContext.Request.Headers["Authorization"] = authorizationHeader;
        }

        var scheme = new AuthenticationScheme(
            McpApiKeyAuthenticationDefaults.AuthenticationScheme,
            displayName: null,
            handlerType: typeof(McpApiKeyAuthenticationHandler));

        var authOptionsMonitor = CreateOptionsMonitor(new McpApiKeyAuthenticationOptions());
        var serverOptionsMonitor = CreateOptionsMonitor(serverOptions);

        var handler = new McpApiKeyAuthenticationHandler(
            authOptionsMonitor,
            serverOptionsMonitor,
            SiteServiceFactory.Create(settings ?? new McpServerSettings()),
            cache ?? new McpServerApiKeyCache(new StubClock()),
            NullLoggerFactory.Instance,
            System.Text.Encodings.Web.UrlEncoder.Default);

        await handler.InitializeAsync(scheme, httpContext);

        return await handler.AuthenticateAsync();
    }

    private static TestOptionsMonitor<T> CreateOptionsMonitor<T>(T value)
        where T : class, new()
    {
        return new TestOptionsMonitor<T>(value);
    }

    private sealed class MutableClock : IClock
    {
        public DateTime UtcNow { get; set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public ITimeZone GetTimeZone(string timeZoneId) => throw new NotSupportedException();

        public ITimeZone[] GetTimeZones() => throw new NotSupportedException();

        public ITimeZone GetSystemTimeZone() => throw new NotSupportedException();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => throw new NotSupportedException();
    }

    private sealed class TestOptionsMonitor<T> : IOptionsMonitor<T>
    {
        public TestOptionsMonitor(T value) => CurrentValue = value;

        public T CurrentValue { get; }

        public T Get(string name) => CurrentValue;

        public IDisposable OnChange(Action<T, string> listener) => null;
    }
}
