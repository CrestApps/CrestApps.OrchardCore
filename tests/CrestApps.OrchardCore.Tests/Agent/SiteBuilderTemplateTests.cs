using CrestApps.OrchardCore.Tests.AI.Agents;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The Site builder profile names agents and tools as text, so a name that is wrong or was changed is found here and not by
/// a profile that quietly works without it.
/// </summary>
public sealed class SiteBuilderTemplateTests
{
    private static readonly string _module = Path.Combine(FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.AI.Agent");

    [Theory]
    [InlineData("site-builder")]
    [InlineData("content-agent")]
    [InlineData("theme-designer-agent")]
    public void ATemplate_NamesToolsThatAreRegistered(string template)
    {
        // Act
        var names = Read(template)["ToolNames"].Split(',', StringSplitOptions.TrimEntries);

        // Assert
        Assert.NotEmpty(names);
        Assert.All(names, name => Assert.True(AIAgentRosterTests.RegisteredTools.TryGetTool(name, out _), $"The tool '{name}' is not registered."));
    }

    [Fact]
    public void TheSiteBuilder_NamesAgentsThatExist_AndIsAChatThatChecksItsWork()
    {
        // Arrange
        var values = Read("site-builder");
        var source = string.Join('\n', Directory.GetFiles(Path.Combine(_module, "Agents"), "*.cs").Select(File.ReadAllText));

        // Assert
        Assert.Equal("Chat", values["ProfileType"]);
        Assert.Contains("checkSitePages", values["ToolNames"], StringComparison.Ordinal);
        Assert.All(values["AgentNames"].Split(',', StringSplitOptions.TrimEntries), name => Assert.Contains($"AgentName = \"{name}\"", source, StringComparison.Ordinal));
    }

    private static Dictionary<string, string> Read(string template)
        => File.ReadAllText(Path.Combine(_module, "Templates", "Profiles", template + ".md"))
            .Split("---", 3, StringSplitOptions.None)[1]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Contains(':', StringComparison.Ordinal))
            .ToDictionary(line => line[..line.IndexOf(':', StringComparison.Ordinal)], line => line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim(), StringComparer.Ordinal);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
