using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// A page may show more than one tool picker: the AI settings page has one for the MCP server and one for WebMCP. An id
/// that both use makes the label or "Select all" of one change the other, so a tool could be exposed where nobody ticked
/// it.
/// </summary>
public sealed class AIToolPickerViewsTests
{
    [Theory]
    [InlineData("CrestApps.OrchardCore.AI/Views/EditProfileTools.Edit.cshtml")]
    [InlineData("CrestApps.OrchardCore.AI/Views/EditToolInstances.Edit.cshtml")]
    [InlineData("CrestApps.OrchardCore.AI.Chat.Interactions/Views/ChatInteractionTools.Edit.cshtml")]
    public void ThePicker_HasNoFixedId(string view)
    {
        // Act
        var text = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "Modules", view));
        var ids = Regex.Matches(text, "\\s(?:id|for)=\"(?<id>[^\"]*)\"").Select(match => match.Groups["id"].Value).ToList();

        // Assert
        Assert.NotEmpty(ids);
        Assert.All(ids, id => Assert.StartsWith("@", id, StringComparison.Ordinal));
        Assert.DoesNotContain("getElementById('", text, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
