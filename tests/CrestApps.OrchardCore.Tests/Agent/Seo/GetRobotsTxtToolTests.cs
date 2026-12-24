using System.Text;
using CrestApps.OrchardCore.AI.Agent.Seo;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Moq;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.Tests.Agent.Seo;

/// <summary>
/// The robots.txt tool returns what the site serves: a static robots.txt file when there is one, otherwise the file
/// Orchard Core builds.
/// </summary>
public sealed class GetRobotsTxtToolTests
{
    [Fact]
    public async Task InvokeAsync_WithoutAFile_ReturnsTheFileTheSiteBuilds()
    {
        // Arrange
        var services = CreateServices(RobotsFile.FromContent("User-agent: *\nDisallow: /admin\n"));

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetRobotsTxtTool(), services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("settings", json.GetProperty("source").GetString());
        Assert.Equal("User-agent: *\nDisallow: /admin\n", json.GetProperty("content").GetString());
        Assert.False(json.TryGetProperty("truncated", out _));
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task InvokeAsync_WithAPhysicalFile_ReturnsTheFileAndSaysTheSettingsHaveNoEffect()
    {
        // Arrange
        var services = CreateServices(StaticFile("User-agent: *\nDisallow: /"));

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetRobotsTxtTool(), services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("file", json.GetProperty("source").GetString());
        Assert.Equal("User-agent: *\nDisallow: /", json.GetProperty("content").GetString());
        Assert.Contains("have no effect", json.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WithAVeryLongFile_CutsTheContentAndSaysSo()
    {
        // Arrange
        var services = CreateServices(StaticFile(new string('a', 25_000)));

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetRobotsTxtTool(), services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.Equal(20_000, json.GetProperty("content").GetString().Length);
    }

    private static RobotsFile StaticFile(string content)
    {
        var file = new Mock<IFileInfo>();
        file.Setup(info => info.Exists).Returns(true);
        file.Setup(info => info.CreateReadStream()).Returns(() => new MemoryStream(Encoding.UTF8.GetBytes(content)));

        return RobotsFile.FromStaticFile(file.Object);
    }

    private static ServiceProvider CreateServices(RobotsFile robotsFile)
    {
        var robotsFileService = new Mock<IRobotsFileService>();
        robotsFileService.Setup(service => service.GetAsync()).ReturnsAsync(robotsFile);

        var services = AgentToolTestContext.CreateServices();
        services.AddSingleton(robotsFileService.Object);

        return services.BuildServiceProvider();
    }
}
