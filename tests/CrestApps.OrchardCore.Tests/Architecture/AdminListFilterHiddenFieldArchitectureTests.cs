using System.IO;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// A list filter drawn in the admin list's toolbar (<c>AdminListFilter</c>) posts its select with the form of the list.
/// A hidden field of the same name in that form, placed before the toolbar, is posted first, and model binding keeps the
/// first value: choosing a filter then reloads the list with the old one. The filter's select is the only field of its
/// name.
/// </summary>
public sealed partial class AdminListFilterHiddenFieldArchitectureTests
{
    [Fact]
    public void NoModule_PostsAToolbarFilter_AlsoAsAHiddenField()
    {
        // Arrange
        var repositoryRoot = ProjectReferenceRulesTests.FindRepositoryRoot();
        var modules = Directory.EnumerateDirectories(Path.Combine(repositoryRoot, "src", "Modules"));
        var found = new List<string>();
        var filtersSeen = 0;

        // Act
        foreach (var module in modules)
        {
            var names = SourceTreeFiles.Enumerate(module, "*.cs", SourceTreeFiles.IsBuildOutputDirectory)
                .SelectMany(file => FilterName().Matches(File.ReadAllText(file)).Select(match => match.Groups["name"].Value))
                .ToHashSet(StringComparer.Ordinal);

            if (names.Count == 0)
            {
                continue;
            }

            filtersSeen += names.Count;

            foreach (var view in SourceTreeFiles.Enumerate(module, "*.cshtml", SourceTreeFiles.IsBuildOutputDirectory))
            {
                var lines = File.ReadAllLines(view);

                for (var i = 0; i < lines.Length; i++)
                {
                    if (HiddenField().Match(lines[i]) is { Success: true } match && names.Contains(match.Groups["name"].Value))
                    {
                        found.Add($"{Path.GetRelativePath(repositoryRoot, view).Replace('\\', '/')}:{i + 1} ({match.Groups["name"].Value})");
                    }
                }
            }
        }

        // Assert
        Assert.True(filtersSeen > 10, $"Only {filtersSeen} toolbar filters were found; the scan no longer matches how lists add their filters.");
        Assert.True(found.Count == 0,
            "These hidden fields have the name of a filter in the list's toolbar, so the filter's choice is never read. Remove them:"
            + Environment.NewLine + string.Join(Environment.NewLine, found.Order(StringComparer.Ordinal).Select(entry => "    " + entry)));
    }

    [Theory]
    [InlineData("    <input asp-for=\"Options.Status\" type=\"hidden\" />", "Options.Status")]
    [InlineData("<input type=\"hidden\" asp-for=\"Options.Kind\" />", "Options.Kind")]
    [InlineData("<input type=\"hidden\" name=\"Options.ConnectionId\" value=\"@Model.Options.ConnectionId\" />", "Options.ConnectionId")]
    [InlineData("<input asp-for=\"Options.Search\" class=\"form-control\" type=\"search\" />", null)]
    [InlineData("<select name=\"Options.Status\" asp-items=\"options.Statuses\"></select>", null)]
    public void HiddenField_MatchesHiddenInputsOnly(string line, string expected)
    {
        // Act
        var match = HiddenField().Match(line);

        // Assert
        Assert.Equal(expected, match.Success ? match.Groups["name"].Value : null);
    }

    [GeneratedRegex(@"new\s+AdminListFilter\(\s*""(?<name>[^""]+)""")]
    private static partial Regex FilterName();

    [GeneratedRegex(@"<input\b(?=[^>]*\btype=""hidden"")[^>]*\b(?:asp-for|name)=""(?<name>[^""]+)""")]
    private static partial Regex HiddenField();
}
