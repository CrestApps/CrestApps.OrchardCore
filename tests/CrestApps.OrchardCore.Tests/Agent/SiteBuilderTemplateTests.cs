using CrestApps.OrchardCore.AI.Agent.SiteBuilding;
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
    public void TheSiteBuilder_NamesAgentsThatExist_AndLeavesTheRestToThem()
    {
        // Arrange
        var values = Read("site-builder");
        var source = string.Join('\n', Directory.GetFiles(Path.Combine(_module, "Agents"), "*.cs").Select(File.ReadAllText));

        // Assert
        Assert.Equal("Chat", values["ProfileType"]);
        Assert.True(SiteBuilderAgents.CanBuildSite(values["AgentNames"].Split(',', StringSplitOptions.TrimEntries)));
        Assert.DoesNotContain("ToolNames", values.Keys);
        Assert.All(values["AgentNames"].Split(',', StringSplitOptions.TrimEntries), name => Assert.Contains($"AgentName = \"{name}\"", source, StringComparison.Ordinal));
    }

    [Fact]
    public void TheSiteBuilder_NeedsTheFeaturesOfEveryAgentItNames()
    {
        // Arrange: a profile keeps only the agents the site has when it is made, so one whose feature is turned on later by the
        // Site builder itself would be missing from it for good. The Features feature is always on.
        var values = Read("site-builder");
        string[] features = [OrchardCoreFeatureIds.Features, .. values["RequiresFeatures"].Split(',', StringSplitOptions.TrimEntries)];

        // Act
        var missing = values["AgentNames"].Split(',', StringSplitOptions.TrimEntries).Where(agent => !AIAgentRosterTests.IsListedWith(agent, features));

        // Assert
        Assert.Empty(missing);
    }

    [Fact]
    public void TheSiteBuilder_WaitsForTheAgentsOfTheFeaturesItTurnsOnItself()
    {
        // Arrange
        var values = Read("site-builder");
        string[] features = [OrchardCoreFeatureIds.Features, .. values["RequiresFeatures"].Split(',', StringSplitOptions.TrimEntries)];

        // Assert: nobody has to turn Workflows on by hand before the profile can be made.
        Assert.DoesNotContain(OrchardCoreFeatureIds.Workflows, features);
        Assert.Equal(["workflow-agent"], values["LaterAgentNames"].Split(',', StringSplitOptions.TrimEntries));
        Assert.True(AIAgentRosterTests.IsListedWith("workflow-agent", [.. features, OrchardCoreFeatureIds.Workflows]));
    }

    [Theory]
    [InlineData("site-builder")]
    [InlineData("theme-designer-agent")]
    public void ATemplateForLongJobs_LeavesTheTemperatureToTheModel(string template)
    {
        // Some reasoning models, which are the ones that are good at long jobs, refuse a request that sets one.
        Assert.DoesNotContain("Temperature", Read(template).Keys);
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
