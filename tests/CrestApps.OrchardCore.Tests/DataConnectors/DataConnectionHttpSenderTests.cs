using System.Net;
using System.Net.Http;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// The sender other modules call a data connection's API with: it signs in with the connection's credentials, and keeps
/// the tokens of a caller's own settings apart from the connection's.
/// </summary>
public sealed class DataConnectionHttpSenderTests
{
    [Fact]
    public async Task SendForJsonAsync_UsesTheConnectionsSettingsAndSecrets()
    {
        // Arrange
        var client = DataConnectorHttpTests.CreateClient(_ => StubHttpHandler.Json("""{ "id": 7 }"""), out var handler);
        var context = Context(new HttpAuthenticationSettings { Type = HttpAuthenticationType.Bearer }, (HttpAuthenticationSecrets.BearerToken, "abc"));
        var request = new DataConnectionHttpRequest(context, "v1/items?page=2")
        {
            Method = HttpMethod.Post,
            CreateContent = () => new StringContent("body"),
        };

        // Act
        using var document = await new DataConnectionHttpSender(client).SendForJsonAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(7, document.RootElement.GetProperty("id").GetInt32());
        Assert.Equal((HttpMethod.Post, new Uri("https://api.example.com/v1/items?page=2"), "Bearer abc", "body"), Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task SendForJsonAsync_WithOtherSettings_KeepsTheirTokensApart()
    {
        // Arrange
        var tokens = 0;
        var client = DataConnectorHttpTests.CreateClient(
            request => StubHttpHandler.Json(request.RequestUri.AbsolutePath == "/token" ? $$"""{ "access_token": "token-{{++tokens}}", "expires_in": 3600 }""" : "[]"),
            out var handler);
        var context = Context(SignIn("read"), (HttpAuthenticationSecrets.ClientSecret, "secret"));
        var sender = new DataConnectionHttpSender(client);
        var other = new HttpConnectionSettings { BaseUrl = "https://api.example.com", Authentication = SignIn("write") };

        // Act: each of the two ways to sign in is used twice.
        for (var i = 0; i < 2; i++)
        {
            using var saved = await sender.SendForJsonAsync(new DataConnectionHttpRequest(context, "saved"), TestContext.Current.CancellationToken);
            using var own = await sender.SendForJsonAsync(new DataConnectionHttpRequest(context, "own") { Settings = other }, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal(2, tokens);
        Assert.All(handler.Requests.Where(request => request.Uri.AbsolutePath == "/saved"), request => Assert.Equal("Bearer token-1", request.Authorization));
        Assert.All(handler.Requests.Where(request => request.Uri.AbsolutePath == "/own"), request => Assert.Equal("Bearer token-2", request.Authorization));
    }

    [Fact]
    public async Task SendForJsonAsync_AFailureThatStays_ThrowsWithoutTheQueryString()
    {
        // Arrange
        var client = DataConnectorHttpTests.CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound), out _);
        var request = new DataConnectionHttpRequest(Context(new HttpAuthenticationSettings()), "items?key=hidden");

        // Act
        var exception = await Assert.ThrowsAsync<DataConnectorException>(() => new DataConnectionHttpSender(client).SendForJsonAsync(request, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("404", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendForJsonAsync_ToAnotherServer_IsRefused()
    {
        // Arrange
        var client = DataConnectorHttpTests.CreateClient(_ => StubHttpHandler.Json("{}"), out var handler);
        var request = new DataConnectionHttpRequest(Context(new HttpAuthenticationSettings()), "https://elsewhere.example.com/items");

        // Act
        await Assert.ThrowsAsync<DataConnectorException>(() => new DataConnectionHttpSender(client).SendForJsonAsync(request, TestContext.Current.CancellationToken));

        // Assert
        Assert.Empty(handler.Requests);
    }

    private static HttpAuthenticationSettings SignIn(string scope)
        => new() { Type = HttpAuthenticationType.OAuth2, ClientId = "client", TokenUrl = "https://api.example.com/token", Scope = scope };

    private static DataConnectorContext Context(HttpAuthenticationSettings authentication, params (string Name, string Value)[] secrets)
    {
        var connection = new DataConnection { ItemId = "connection" };
        connection.Put(new HttpConnectionSettings { BaseUrl = "https://api.example.com", Authentication = authentication });

        return new DataConnectorContext(connection, DataConnectorHttpTests.Secrets(secrets));
    }
}
