using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Mcp;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Mcp;

public sealed class McpConnectionSignInHandlerTests
{
    // The editor passes no data, and the handler of CrestApps.Core then rebuilt the sign-in from nothing: opening a
    // connection to choose a secret and saving it removed its user name, and the server was called without a sign-in.
    [Fact]
    public async Task UpdatingAsync_FromAnEditor_KeepsTheSignIn()
    {
        // Arrange
        var services = new ServiceCollection().AddLogging().AddLocalization().AddDataProtection().Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton(Mock.Of<IHttpContextAccessor>())
            .AddSingleton(Mock.Of<IClock>())
            .AddSingleton(Mock.Of<IAIToolAccessChangeSink>())
            .AddSingleton(Mock.Of<IConnectionAuthHeaderBuilder>())
            .AddScoped<AIToolAccessChangeRecorder>();
        new Startup(new PassThroughStringLocalizer<Startup>()).ConfigureServices(services);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var connection = new McpConnection { DisplayText = "Orders", Source = McpConstants.TransportTypes.Sse };
        connection.Put(new SseMcpConnectionMetadata
        {
            Endpoint = new Uri("https://mcp.example.com/sse"),
            AuthenticationType = ClientAuthenticationType.Basic,
            BasicUsername = "bob",
            BasicPassword = "protected",
        });
        var context = new UpdatingContext<McpConnection>(connection, data: null);

        // Act
        foreach (var handler in scope.ServiceProvider.GetServices<ICatalogEntryHandler<McpConnection>>())
        {
            await handler.UpdatingAsync(context, TestContext.Current.CancellationToken);
        }

        // Assert
        var metadata = connection.GetOrCreate<SseMcpConnectionMetadata>();
        Assert.Equal("bob", metadata.BasicUsername);
        Assert.Equal("protected", metadata.BasicPassword);
        Assert.Equal(ClientAuthenticationType.Basic, metadata.AuthenticationType);
    }
}
