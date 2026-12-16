using System.IO;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Finds attributes written inside an XML documentation comment, such as <c>/// &lt;/summary&gt;[RequireFeatures(...)]</c>.
/// The compiler reads the attribute as comment text, so it never applies: a <c>[RequireFeatures]</c> startup lost this
/// way runs on every tenant, also where the feature it needs is off.
/// </summary>
public sealed partial class AttributeInDocCommentArchitectureTests
{
    [Fact]
    public void NoAttribute_IsWrittenInsideADocComment()
    {
        // Arrange
        var repositoryRoot = ProjectReferenceRulesTests.FindRepositoryRoot();
        var found = new List<string>();
        var scanned = 0;

        // Act
        foreach (var root in new[] { "src", "tests" })
        {
            foreach (var file in SourceTreeFiles.Enumerate(Path.Combine(repositoryRoot, root), "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) == "node_modules"))
            {
                scanned++;

                var lines = File.ReadAllLines(file);

                for (var i = 0; i < lines.Length; i++)
                {
                    if (AttributeInDocComment().IsMatch(lines[i]))
                    {
                        found.Add($"{Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/')}:{i + 1}");
                    }
                }
            }
        }

        // Assert
        Assert.True(scanned > 5000, $"Only {scanned} source files were scanned; the scan no longer matches the repository layout.");
        Assert.True(found.Count == 0,
            "These lines put an attribute inside a /// comment, where it does nothing. Move it to a line of its own:"
            + Environment.NewLine + string.Join(Environment.NewLine, found.Order(StringComparer.Ordinal).Select(entry => "    " + entry)));
    }

    [Theory]
    [InlineData("/// </summary>[RequireFeatures(ResourcePlanningConstants.Features.ResourcePlanning)]", true)]
    [InlineData("    /// </remarks> [Fact]", true)]
    [InlineData("/// [RequireFeatures(\"OrchardCore.Workflows\")]", true)]
    [InlineData("    /// [Obsolete]", true)]
    [InlineData("/// The feature named by a <c>[Feature]</c> attribute.", false)]
    [InlineData("/// Fields are written as <c>[name]</c> and <c>[name.row]</c>.", false)]
    [InlineData("/// </summary>", false)]
    [InlineData("[RequireFeatures(ResourcePlanningConstants.Features.ResourcePlanning)]", false)]
    public void AttributeInDocComment_MatchesAttributesButNotCodeSamples(string line, bool expected)
    {
        // Act
        var actual = AttributeInDocComment().IsMatch(line);

        // Assert
        Assert.Equal(expected, actual);
    }

    // A /// line where an attribute follows a closing tag, or that holds nothing but an attribute. An attribute quoted in
    // the text sits inside <c>...</c>, after an opening tag, so it isn't matched.
    [GeneratedRegex(@"^\s*///(?:.*</[A-Za-z]+>\s*\[[A-Z][\w.]*(?:\(.*\))?\]|\s*\[[A-Z][\w.]*(?:\(.*\))?\]\s*$)")]
    private static partial Regex AttributeInDocComment();
}
