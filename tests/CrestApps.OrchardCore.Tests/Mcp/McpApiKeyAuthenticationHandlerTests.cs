using System.Security.Claims;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;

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
    // Helpers
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKeyMode_StoredHash_CorrectKey_Succeeds()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            $"Bearer {ValidApiKey}",
            new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(ValidApiKey) });

        Assert.True(result.Succeeded);
        AssertValidTicket(result);
    }

    [Fact]
    public async Task ApiKeyMode_StoredHash_WrongKey_ReturnsFail()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            "Bearer wrong-key",
            new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(ValidApiKey) });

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
            new McpServerSettings { ApiKeyHash = hash });

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ApiKeyMode_KeyAnOlderVersionStoredInPlainText_StillSignsIn()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey },
            $"Bearer {ValidApiKey}",
            new McpServerSettings { ApiKey = ValidApiKey });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task ApiKeyMode_KeyFromTheShellConfiguration_WinsOverTheStoredHash()
    {
        var result = await AuthenticateAsync(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.ApiKey, ApiKey = "configured-key" },
            $"Bearer {ValidApiKey}",
            new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(ValidApiKey) });

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ApiKeyMode_KeyAnOlderVersionStoredWithSpaces_SignsInWithTheTrimmedKey()
    {
        // The site trims a key before hashing it, and the handler trims the presented key, so both sides agree.
        var settings = new McpServerSettings { ApiKey = $" {ValidApiKey} " };
        McpServerApiKeys.Protect(settings);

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

        Assert.True(McpServerApiKeys.Protect(settings));
        Assert.Null(settings.ApiKey);
        Assert.Equal(AIApiKeys.Hash(ValidApiKey), settings.ApiKeyHash);
        Assert.False(McpServerApiKeys.Protect(settings));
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
        await McpServerApiKeys.ProtectStoredKeyAsync(siteService.Object);
        await McpServerApiKeys.ProtectStoredKeyAsync(siteService.Object);

        // Assert
        var stored = site.As<McpServerSettings>();
        Assert.Null(stored.ApiKey);
        Assert.Equal(AIApiKeys.Hash(ValidApiKey), stored.ApiKeyHash);
        siteService.Verify(service => service.UpdateSiteSettingsAsync(site), Moq.Times.Once());
    }

    /// <summary>
    /// Verifies that both ways a plain key reaches the database outside the settings page, the upgrade of an older site
    /// and a recipe's Settings step, hash it: the migration and the recipe event each call the shared protect step.
    /// </summary>
    [Fact]
    public void TheMigrationAndTheRecipeEvent_BothProtectAStoredPlainKey()
    {
        // Arrange
        var root = CrestApps.OrchardCore.Tests.Architecture.ProjectReferenceRulesTests.FindRepositoryRoot();
        var module = Path.Combine(root, "src", "Modules", "CrestApps.OrchardCore.AI.Mcp");

        // Act
        var migration = File.ReadAllText(Path.Combine(module, "Migrations", "McpServerApiKeyMigrations.cs"));
        var recipeEvent = File.ReadAllText(Path.Combine(module, "Recipes", "McpServerApiKeyRecipeEvents.cs"));
        var startup = File.ReadAllText(Path.Combine(module, "Startup.cs"));

        // Assert
        Assert.Contains("McpServerApiKeys.ProtectStoredKeyAsync(", migration, StringComparison.Ordinal);
        Assert.Contains("McpServerApiKeys.ProtectStoredKeyAsync(", recipeEvent, StringComparison.Ordinal);
        Assert.Contains("McpServerApiKeyMigrations", startup, StringComparison.Ordinal);
        Assert.Contains("McpServerApiKeyRecipeEvents", startup, StringComparison.Ordinal);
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
        McpServerSettings storedSettings = null)
    {
        var httpContext = new DefaultHttpContext();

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
            SiteServiceFactory.Create(storedSettings ?? new McpServerSettings()),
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

    private sealed class TestOptionsMonitor<T> : IOptionsMonitor<T>
    {
        public TestOptionsMonitor(T value) => CurrentValue = value;

        public T CurrentValue { get; }

        public T Get(string name) => CurrentValue;

        public IDisposable OnChange(Action<T, string> listener) => null;
    }
}
