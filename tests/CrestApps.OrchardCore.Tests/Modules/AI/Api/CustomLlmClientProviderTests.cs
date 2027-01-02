using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Providers.CustomLlm;
using CrestApps.OrchardCore.Core.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// The socket of a custom LLM connection is opened under the rule of the other model providers' clients: not to the site's
/// own network, unless the host allows a private one.
/// </summary>
public sealed class CustomLlmClientProviderTests
{
    [Theory]
    [InlineData("127.0.0.1", "Production", false, false)]
    [InlineData("localhost", "Production", false, false)]
    [InlineData("127.0.0.1", "Production", true, true)]
    [InlineData("127.0.0.1", "Development", false, true)]
    public async Task TheAddressIsChecked_WhenTheSocketOpens(string host, string environment, bool allowPrivateNetwork, bool isAnswered)
    {
        // Arrange
        using var server = new CustomLlmServer();
        await using var services = new ServiceCollection()
            .AddHttpClient()
            .AddSingleton(Mock.Of<IHostEnvironment>(value => value.EnvironmentName == environment))
            .Configure<AIEgressOptions>(options => options.AllowPrivateNetwork = allowPrivateNetwork)
            .AddAIEgressGuards()
            .BuildServiceProvider();
        var connection = new AIProviderConnectionEntry(new Dictionary<string, object>
        {
            ["Endpoint"] = server.Address.Replace("127.0.0.1", host, StringComparison.Ordinal),
            ["ApiKey"] = "agent-key",
        });
        var client = await new CustomLlmClientProvider(services).GetChatClientAsync(connection, "my-agent");

        // Act
        var exception = await Record.ExceptionAsync(async () =>
        {
            var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Hi")], cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal("Hello.", response.Text);
        });

        // Assert
        if (isAnswered)
        {
            Assert.Null(exception);
            Assert.Equal("Bearer agent-key", Assert.Single(server.Authorizations));
        }
        else
        {
            Assert.Contains(EgressNetwork.RefusedMessage, exception?.ToString(), StringComparison.Ordinal);
            Assert.Empty(server.Authorizations);
        }
    }
}
