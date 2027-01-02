using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Keeps <c>docs/engineering/ai/tool-coverage/05-office-work.md</c> true: the tools it says exist do, and the ones it
/// says are missing don't.
/// </summary>
public sealed partial class OfficeWorkCoverageTests
{
    private const string MapPath = "docs/engineering/ai/tool-coverage/05-office-work.md";

    private static readonly Lazy<HashSet<string>> _tools = new(ReadToolNames);

    private static readonly Lazy<List<CoverageRow>> _rows = new(ReadRows);

    [Fact]
    public void EveryToolTheMapNames_Exists()
    {
        // Arrange
        var unknown = _rows.Value
            .SelectMany(row => row.Existing.Where(tool => !_tools.Value.Contains(tool)).Select(tool => $"{row.Step}: {tool}"))
            .ToList();

        // Assert
        Assert.True(unknown.Count == 0, Ratchet.BuildMessage($"{MapPath} names tools in 'On main' that no module has. Correct the name, or move the tool to 'Missing':", unknown));
    }

    [Fact]
    public void EveryToolTheMapCallsMissing_IsMissing()
    {
        // Arrange
        var built = _rows.Value
            .SelectMany(row => row.Missing.Where(_tools.Value.Contains).Select(tool => $"{row.Step}: {tool}"))
            .ToList();

        // Assert
        Assert.True(built.Count == 0, Ratchet.BuildMessage($"These tools exist now. Move them to 'On main' in {MapPath}:", built));
    }

    [Fact]
    public void TheMap_IsRead()
    {
        // Assert
        Assert.True(_rows.Value.Count > 50, $"Only {_rows.Value.Count} steps were found in {MapPath}; the test no longer matches its tables.");
        Assert.True(_tools.Value.Count > 500, $"Only {_tools.Value.Count} names were found in the source; the scan no longer matches it.");
        Assert.All(_rows.Value, row => Assert.True(row.Existing.Count + row.Missing.Count > 0 || row.HasReason, $"'{row.Step}' names no tool and no item of the plan."));
    }

    private static HashSet<string> ReadToolNames()
    {
        return Ratchet.EnumerateFiles("src")
            .SelectMany(file => ToolNamePattern().Matches(Ratchet.ReadAllText(file)))
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static List<CoverageRow> ReadRows()
    {
        var rows = new List<CoverageRow>();

        foreach (var line in File.ReadAllLines(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), MapPath)))
        {
            if (!line.StartsWith('|') || line.StartsWith("| Step ", StringComparison.Ordinal) || line.StartsWith("| ---", StringComparison.Ordinal))
            {
                continue;
            }

            var cells = line.Trim().Trim('|').Split('|');

            Assert.True(cells.Length == 4, $"A row of {MapPath} has {cells.Length} columns instead of 4: {line}");

            rows.Add(new CoverageRow(
                cells[0].Trim(),
                ReadNames(cells[1]),
                [.. ReadNames(cells[2]), .. ReadNames(cells[3])],
                !string.IsNullOrWhiteSpace(cells[3])));
        }

        return rows;
    }

    private static List<string> ReadNames(string cell)
    {
        return NamePattern().Matches(cell).Select(match => match.Groups["name"].Value).ToList();
    }

    // A tool is registered under a constant, or under a text beside its registration.
    [GeneratedRegex("""(const string \w+ = |AddCoreAITool<[^(]*>\(\s*)"(?<name>[a-z][A-Za-z_]+)"(?=[;,)])""")]
    private static partial Regex ToolNamePattern();

    [GeneratedRegex("`(?<name>[A-Za-z_]+)`")]
    private static partial Regex NamePattern();

    private sealed record CoverageRow(string Step, List<string> Existing, List<string> Missing, bool HasReason);
}
