using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Tests.Agent.AIModels;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// The API key editor's rules, which moved from the API key driver into <see cref="AIApiKeyValidator"/>. These pin what
/// the editor did before the move: a browser key keeps only its web sites and profiles and chats only; a server key
/// keeps only its scopes and roles; each missing value gives the same error on the same field; and the kind is never
/// changed.
/// </summary>
public sealed class AIApiKeyValidatorTests
{
    private static readonly DateTime _expires = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly PassThroughStringLocalizer<AIApiKeyValidatorTests> _localizer = new();

    /// <summary>
    /// A good browser key is saved with its tidied web sites and profiles, the chat scope only and no roles.
    /// </summary>
    [Fact]
    public void Apply_WhenABrowserKeyIsGood_KeepsItsSitesAndProfilesAndChatsOnly()
    {
        // Arrange
        var key = new AIApiKey { Kind = AIApiKeyKind.Browser, Scopes = ["profiles"], Roles = ["Editor"] };

        // Act
        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = "  Web chat  ",
            Enabled = true,
            ExpiresUtc = _expires,
            AllowedOrigins = ["https://www.example.com/", "HTTPS://WWW.EXAMPLE.COM", "  ", "http://shop.example.com"],
            AllowedProfileIds = ["support", "", "support", "sales"],
            Scopes = ["conversations"],
            Roles = ["Administrator"],
        }, _localizer);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Web chat", key.Name);
        Assert.True(key.Enabled);
        Assert.Equal(_expires, key.ExpiresUtc);
        Assert.Equal(["https://www.example.com", "http://shop.example.com"], key.AllowedOrigins);
        Assert.Equal(["support", "sales"], key.AllowedProfileIds);
        Assert.Equal([AIApiKeys.Scopes.Chat], key.Scopes);
        Assert.Empty(key.Roles);
        Assert.Equal(AIApiKeyKind.Browser, key.Kind);
    }

    /// <summary>
    /// A good server key is saved with its known scopes and its roles, and no web sites or profiles.
    /// </summary>
    [Fact]
    public void Apply_WhenAServerKeyIsGood_KeepsItsKnownScopesAndRolesOnly()
    {
        // Arrange
        var key = new AIApiKey { Kind = AIApiKeyKind.Server, AllowedOrigins = ["https://old.example.com"], AllowedProfileIds = ["old"] };

        // Act
        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = "Back office",
            Scopes = [AIApiKeys.Scopes.Profiles, "not-a-scope", AIApiKeys.Scopes.Profiles, AIApiKeys.Scopes.Conversations],
            Roles = ["Editor", "editor", ""],
            AllowedOrigins = ["https://www.example.com"],
            AllowedProfileIds = ["support"],
        }, _localizer);

        // Assert
        Assert.Empty(errors);
        Assert.Equal([AIApiKeys.Scopes.Profiles, AIApiKeys.Scopes.Conversations], key.Scopes);
        Assert.Equal(["Editor"], key.Roles);
        Assert.Empty(key.AllowedOrigins);
        Assert.Empty(key.AllowedProfileIds);
        Assert.False(key.Enabled);
        Assert.Null(key.ExpiresUtc);
    }

    /// <summary>
    /// A browser key with no name, no web site or a web site that is not an origin, and no profile gives the editor's
    /// errors on their fields.
    /// </summary>
    [Fact]
    public void Apply_WhenABrowserKeyIsIncomplete_ReturnsTheEditorsErrorsOnTheirFields()
    {
        // Arrange
        var key = new AIApiKey { Kind = AIApiKeyKind.Browser };

        // Act
        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = " ",
            AllowedOrigins = ["https://www.example.com/chat"],
            AllowedProfileIds = [],
        }, _localizer);

        // Assert
        Assert.Equal(
            [
                ("Name", "The name is required."),
                ("AllowedOrigins", "Enter each web site as its origin, such as https://www.example.com."),
                ("AllowedProfileIds", "Choose the profiles the key may chat with."),
            ],
            errors.Select(error => (error.MemberNames.Single(), error.ErrorMessage)));
    }

    /// <summary>
    /// A server key with no known scope and no role gives the editor's errors on their fields.
    /// </summary>
    [Fact]
    public void Apply_WhenAServerKeyIsIncomplete_ReturnsTheEditorsErrorsOnTheirFields()
    {
        // Arrange
        var key = new AIApiKey { Kind = AIApiKeyKind.Server };

        // Act
        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = "Back office",
            Scopes = ["not-a-scope"],
            Roles = null,
        }, _localizer);

        // Assert
        Assert.Equal(
            [
                ("Scopes", "Choose at least one area the key may call."),
                ("Roles", "Choose the roles whose permissions the key acts with."),
            ],
            errors.Select(error => (error.MemberNames.Single(), error.ErrorMessage)));
    }

    /// <summary>
    /// A browser key with no web site at all is refused too, as the editor refused an empty list.
    /// </summary>
    [Fact]
    public void Apply_WhenABrowserKeyHasNoSite_AsksForASite()
    {
        // Arrange
        var key = new AIApiKey { Kind = AIApiKeyKind.Browser };

        // Act
        var errors = AIApiKeyValidator.Apply(key, new AIApiKeyValues
        {
            Name = "Web chat",
            AllowedOrigins = [],
            AllowedProfileIds = ["support"],
        }, _localizer);

        // Assert
        var error = Assert.Single(errors);
        Assert.Equal("AllowedOrigins", error.MemberNames.Single());
    }

    /// <summary>
    /// An origin is an absolute http or https address with no path or query, as the editor accepted.
    /// </summary>
    [Theory]
    [InlineData("https://www.example.com", true)]
    [InlineData("http://localhost:5000", true)]
    [InlineData("https://www.example.com/chat", false)]
    [InlineData("https://www.example.com?x=1", false)]
    [InlineData("ftp://www.example.com", false)]
    [InlineData("www.example.com", false)]
    public void IsOrigin_AcceptsOnlyAnOrigin(string value, bool expected)
    {
        // Act
        var isOrigin = AIApiKeyValidator.IsOrigin(value);

        // Assert
        Assert.Equal(expected, isOrigin);
    }
}
