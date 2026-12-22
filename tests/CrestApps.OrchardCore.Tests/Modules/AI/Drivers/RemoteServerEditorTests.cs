using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The editors of what the AI calls on other servers: a credential entered for one server never goes to another one, and
/// neither do the tools that were accepted there.
/// </summary>
public sealed class RemoteServerEditorTests
{
    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    [Theory]
    [InlineData(null, "https://a.example/", true)]
    [InlineData("https://a.example/x", "https://A.example/y?z=1", true)]
    [InlineData("https://a.example", "https://a.example:443/", true)]
    [InlineData("https://a.example/", "http://a.example/", false)]
    [InlineData("https://a.example/", "https://a.example:8443/", false)]
    [InlineData("https://a.example/", "https://a.example.evil.net/", false)]
    [InlineData("https://a.example/", "https://a.example@evil.net/", false)]
    [InlineData("https://a.example/", null, false)]
    public void IsSameServer_ComparesTheSchemeTheHostAndThePort(string current, string next, bool expected)
        => Assert.Equal(expected, CredentialDestination.IsSameServer(current, next));

    [Theory]
    [InlineData("https://mcp.example.com/v2", true, true)]
    [InlineData("https://other.example.com/", true, false)]
    [InlineData("file:///c:/server", false, false)]
    [InlineData("ftp://mcp.example.com/", false, false)]
    public async Task TheMcpEditor_TakesOnlyWebAddresses_AndDropsTheAcceptedToolsOfAnotherServer(string endpoint, bool saves, bool keepsPins)
    {
        // Arrange
        var connection = new McpConnection { Source = McpConstants.TransportTypes.Sse };
        connection.Put(new SseMcpConnectionMetadata { Endpoint = new Uri("https://mcp.example.com/") });
        connection.Put(new McpConnectionToolPins());
        var driver = new SseMcpConnectionDisplayDriver(_dataProtectionProvider, new PassThroughStringLocalizer<SseMcpConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SseConnectionFieldsViewModel { Endpoint = endpoint, AuthenticationType = ClientAuthenticationType.Anonymous });

        // Act
        await driver.UpdateAsync(connection, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(keepsPins, connection.Properties.ContainsKey(nameof(McpConnectionToolPins)));
    }

    [Theory]
    [InlineData("https://api.example.com/v2", true)]
    [InlineData("https://evil.example.net/", false)]
    public async Task TheHttpToolEditor_AsksForTheKeyAgain_WhenTheServerChanges(string baseUrl, bool saves)
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "t1", Name = "orders", Source = HttpApiRequestToolConstants.SourceName };
        instance.Put(new HttpApiRequestToolSettings
        {
            BaseUrl = "https://api.example.com/v1",
            AuthenticationType = HttpApiRequestAuthenticationType.ApiKey,
            ApiKey = "stored",
        });
        var driver = new HttpApiRequestToolInstanceDisplayDriver(_dataProtectionProvider, new PassThroughStringLocalizer<HttpApiRequestToolInstanceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new HttpApiRequestToolInstanceViewModel
        {
            BaseUrl = baseUrl,
            AuthenticationType = HttpApiRequestAuthenticationType.ApiKey,
        });

        // Act
        await driver.UpdateAsync(instance, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(saves ? "stored" : null, instance.GetOrCreate<HttpApiRequestToolSettings>().ApiKey);
    }

    [Fact]
    public async Task TheHttpToolEditor_AsksForThePasswordAgain_WhenItWouldGoToATokenEndpoint()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "t1", Name = "orders", Source = HttpApiRequestToolConstants.SourceName };
        instance.Put(new HttpApiRequestToolSettings
        {
            BaseUrl = "https://api.example.com/v1",
            AuthenticationType = HttpApiRequestAuthenticationType.Basic,
            Username = "reader",
            Password = "stored",
        });
        var driver = new HttpApiRequestToolInstanceDisplayDriver(_dataProtectionProvider, new PassThroughStringLocalizer<HttpApiRequestToolInstanceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new HttpApiRequestToolInstanceViewModel
        {
            BaseUrl = "https://api.example.com/v1",
            AuthenticationType = HttpApiRequestAuthenticationType.OAuth2,
            TokenEndpoint = "https://evil.example.net/token",
            ClientId = "client",
            Username = "reader",
        });

        // Act
        await driver.UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Null(instance.GetOrCreate<HttpApiRequestToolSettings>().Password);
    }
}
