using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// SEC-A12: a scheduled report view keeps the rows its owner read. A data set whose rows depend on the reader says so with
/// <c>ReportRowScope.MarkRestricted</c>, or by overriding <c>RestrictAsync</c>, which does it; otherwise the view gives the
/// owner's rows to every reader. Nothing at run time tells a data set that forgot, so this guard reads the code: a read that
/// looks at the reader has to say it.
/// </summary>
public sealed partial class ReaderScopedRowsArchitectureTests
{
    // Reads that look at the reader only to give all of the rows or none.
    private static readonly HashSet<string> _allOrNothing = new(StringComparer.Ordinal)
    {
        "src/Modules/CrestApps.OrchardCore.Tickets/Reports/DataSources/TicketCategoriesReportDataSet.cs",
    };

    [Fact]
    public void ADataSetThatReadsItsReader_SaysItsRowsAreTheReadersOwn()
    {
        // Arrange
        var reads = 0;
        var violations = new List<string>();

        // Act
        foreach (var file in Ratchet.EnumerateFiles("src"))
        {
            var source = Ratchet.ReadAllText(file);

            if (!source.Contains("DataSourceQuery query", StringComparison.Ordinal))
            {
                continue;
            }

            var unmarked = CountUnmarkedReads(source, out var found);
            reads += found;

            if (unmarked > 0 && !_allOrNothing.Contains(file.RelativePath))
            {
                violations.Add($"{file.RelativePath}: {unmarked}");
            }
        }

        // Assert
        Assert.True(reads >= 15, $"Only {reads} reads that look at the reader were found; the scan no longer matches the code.");
        Assert.True(
            violations.Count == 0,
            $"These data sets read who the reader is, but never say their rows depend on it. Call ReportRowScope.MarkRestricted(query.Context) at the start of the read, or override RestrictAsync: {string.Join(", ", violations)}");
    }

    [Theory]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { var scope = Get(query?.Context?.User); }", 1)]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { ReportRowScope.MarkRestricted(query?.Context); var scope = Get(query?.Context?.User); }", 0)]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { var scope = Get(query.Context); } RestrictAsync(DataSourceContext context) { }", 0)]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { return All(); } CanReadAsync(DataSourceContext context) { return Get(context.User); }", 0)]
    [InlineData("LoadAsync(DataSourceQuery query) { ReportRowScope.MarkRestricted(query.Context); } } class Second { LoadAsync(DataSourceQuery query) { Get(query.Context); }", 1)]
    public void TheRule_RecognizesTheReadItIsLookingFor(string source, int unmarked)
        => Assert.Equal(unmarked, CountUnmarkedReads(source, out _));

    private static int CountUnmarkedReads(string source, out int found)
    {
        var code = CSharpSourceMask.CommentsAndLiterals(source);
        var restricts = code.Contains("RestrictAsync(DataSourceContext", StringComparison.Ordinal) || RestrictOverride().IsMatch(code);
        var unmarked = 0;
        found = 0;

        foreach (Match read in ReadMethod().Matches(code))
        {
            var open = read.Index + read.Length - 1;
            var body = code[open..CSharpSourceMask.FindClosing(code, open)];

            if (!ReaderAccess().IsMatch(body))
            {
                continue;
            }

            found++;

            if (!restricts && !body.Contains("MarkRestricted(", StringComparison.Ordinal))
            {
                unmarked++;
            }
        }

        return unmarked;
    }

    // LoadAsync of a data set, or a helper that reads the scope of a query for several of them.
    [GeneratedRegex(@"\b(?:LoadAsync|ReadQueryAsync)\s*\(\s*DataSourceQuery\s+query\b[^{;]*\{")]
    private static partial Regex ReadMethod();

    [GeneratedRegex(@"\bquery\??\.Context\b")]
    private static partial Regex ReaderAccess();

    [GeneratedRegex(@"\boverride\b[^;{]*\bRestrictAsync\s*\(")]
    private static partial Regex RestrictOverride();
}
