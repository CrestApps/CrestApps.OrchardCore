using System.Text.Encodings.Web;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// The API key sign-in hands the request only the roles a key may act as: a role the key was saved with that a service
/// identity may not use (Administrator, a role with a security-critical permission) is left out at sign-in, so nothing
/// after it ever sees that role.
/// </summary>
public sealed class AIApiKeyAuthenticationHandlerTests
{
    [Fact]
    public async Task AServerKey_SignsInWithOnlyTheRolesAKeyMayActAs()
    {
        // Arrange
        var (secret, prefix, hash) = AIApiKeys.Generate(AIApiKeyKind.Server);
        var stored = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Prefix = prefix, Hash = hash, Roles = ["Administrator", "UserAdmins", "Notifier"], LastUsedUtc = DateTime.UtcNow };

        // Act
        var result = await AuthenticateAsync(stored, secret);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(["Notifier"], AIServiceIdentityPrincipals.GetGrantingRoles(result.Principal));
        Assert.Equal(AIToolCallerTrust.Service, AIToolCaller.FromPrincipal(result.Principal).Trust);
    }

    [Fact]
    public async Task AServerKeyWithOnlyRolesItMayNotActAs_SignsInAsAVisitor()
    {
        // Arrange
        var (secret, prefix, hash) = AIApiKeys.Generate(AIApiKeyKind.Server);
        var stored = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Prefix = prefix, Hash = hash, Roles = ["Administrator"], LastUsedUtc = DateTime.UtcNow };

        // Act
        var result = await AuthenticateAsync(stored, secret);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal([OrchardCoreConstants.Roles.Anonymous], AIServiceIdentityPrincipals.GetGrantingRoles(result.Principal));
    }

    [Fact]
    public async Task ABrowserKey_SignsInAsAVisitor_WhateverRolesItWasSavedWith()
    {
        // Arrange
        var (secret, prefix, hash) = AIApiKeys.Generate(AIApiKeyKind.Browser);
        var stored = new AIApiKey { ItemId = "k1", Name = "Widget", Kind = AIApiKeyKind.Browser, Prefix = prefix, Hash = hash, Roles = ["Notifier"], AllowedOrigins = ["https://shop.example.com"], LastUsedUtc = DateTime.UtcNow };

        // Act
        var result = await AuthenticateAsync(stored, secret, "https://shop.example.com");
        var otherSite = await AuthenticateAsync(stored, secret, "https://evil.example.com");

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal([OrchardCoreConstants.Roles.Anonymous], AIServiceIdentityPrincipals.GetGrantingRoles(result.Principal));
        Assert.False(otherSite.Succeeded);
    }

    [Fact]
    public async Task AWrongOrDisabledKey_DoesNotSignIn()
    {
        // Arrange
        var (secret, prefix, hash) = AIApiKeys.Generate(AIApiKeyKind.Server);
        var disabled = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Prefix = prefix, Hash = hash, Roles = ["Notifier"], Enabled = false };
        var enabled = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Prefix = prefix, Hash = hash, Roles = ["Notifier"], LastUsedUtc = DateTime.UtcNow };

        // Act
        var wrong = await AuthenticateAsync(enabled, secret[..^1] + (secret[^1] == 'a' ? 'b' : 'a'));
        var off = await AuthenticateAsync(disabled, secret);

        // Assert
        Assert.False(wrong.Succeeded);
        Assert.False(off.Succeeded);
    }

    private static async Task<AuthenticateResult> AuthenticateAsync(AIApiKey stored, string secret, string origin = null)
    {
        var store = new Mock<IAIApiKeyStore>();
        store.Setup(s => s.FindByPrefixAsync(stored.Prefix, It.IsAny<CancellationToken>())).ReturnsAsync(stored);
        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(DateTime.UtcNow);
        var options = new Mock<IOptionsMonitor<AuthenticationSchemeOptions>>();
        options.Setup(o => o.Get(It.IsAny<string>())).Returns(new AuthenticationSchemeOptions());

        var handler = new AIApiKeyAuthenticationHandler(options.Object, NullLoggerFactory.Instance, UrlEncoder.Default, store.Object, clock.Object);
        var context = new DefaultHttpContext { RequestServices = AIServiceIdentityTests.CreateServices() };
        context.Request.Headers[AIApiKeys.HeaderName] = secret;

        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }

        await handler.InitializeAsync(new AuthenticationScheme("AIApiKey", null, typeof(AIApiKeyAuthenticationHandler)), context);

        return await handler.AuthenticateAsync();
    }
}
