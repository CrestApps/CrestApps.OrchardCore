using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The editor of a local MCP connection: the tools an administrator accepted hold for the program the connection starts,
/// so they are kept when it is saved as it was and removed when it starts something else.
/// </summary>
public sealed class StdioMcpConnectionProgramChangeTests
{
    private const string Arguments = "[\"-y\",\"--stdio\"]";
    private const string Variables = "{\"REGION\":\"west\"}";

    [Theory]
    [InlineData("server", Arguments, "/srv/app", Variables, true)]
    [InlineData("other", Arguments, "/srv/app", Variables, false)]
    [InlineData("server", "[\"--stdio\",\"-y\"]", "/srv/app", Variables, false)]
    [InlineData("server", null, "/srv/app", Variables, false)]
    [InlineData("server", Arguments, "/srv/other", Variables, false)]
    [InlineData("server", Arguments, null, Variables, false)]
    [InlineData("server", Arguments, "/srv/app", "{\"REGION\":\"east\"}", false)]
    [InlineData("server", Arguments, "/srv/app", "{\"REGION\":\"west\",\"NODE_OPTIONS\":\"--require /tmp/other.js\"}", false)]
    public async Task TheAcceptedTools_AreKeptOnlyForTheSameProgram(string command, string arguments, string workingDirectory, string environmentVariables, bool keepsPins)
    {
        // Arrange
        var connection = new McpConnection { Source = McpConstants.TransportTypes.StdIo };
        connection.Put(new StdioMcpConnectionMetadata
        {
            Command = "server",
            Arguments = ["-y", "--stdio"],
            WorkingDirectory = "/srv/app",
            EnvironmentVariables = new Dictionary<string, string> { ["REGION"] = "west" },
        });
        connection.Put(new McpConnectionToolPins());

        // Act
        var isValid = await UpdateAsync(connection, command, arguments, workingDirectory, environmentVariables);

        // Assert
        Assert.True(isValid);
        Assert.Equal(command, connection.GetOrCreate<StdioMcpConnectionMetadata>().Command);
        Assert.Equal(keepsPins, connection.Properties.ContainsKey(nameof(McpConnectionToolPins)));
    }

    [Fact]
    public async Task TheFirstProgram_KeepsTheAcceptedTools()
    {
        // Arrange
        var connection = new McpConnection { Source = McpConstants.TransportTypes.StdIo };
        connection.Put(new McpConnectionToolPins());

        // Act
        var isValid = await UpdateAsync(connection, "server", Arguments, "/srv/app", Variables);

        // Assert
        Assert.True(isValid);
        Assert.True(connection.Properties.ContainsKey(nameof(McpConnectionToolPins)));
    }

    private static async Task<bool> UpdateAsync(McpConnection connection, string command, string arguments, string workingDirectory, string environmentVariables)
    {
        var driver = new StdioMcpConnectionDisplayDriver(
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            new FakeAuthorizationService((_, _) => true),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = AuthorizedCallerServiceCollectionExtensions.SignedInUser() } },
            new PassThroughStringLocalizer<StdioMcpConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new StdioConnectionFieldsViewModel
        {
            Command = command,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            EnvironmentVariables = environmentVariables,
        });

        await driver.UpdateAsync(connection, context);

        return context.Updater.ModelState.IsValid;
    }
}
