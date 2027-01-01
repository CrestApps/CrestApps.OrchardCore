using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// No SQL compares a column with a list parameter as <c>IN @ids</c>. Dapper sends a list to PostgreSQL as one array, so
/// the database refuses the statement there, and every test on SQLite or SQL Server passes.
/// <c>ListParameterSql.InList</c> and <c>NotInList</c> write the condition for the database in use.
/// </summary>
public sealed partial class ListParameterSqlArchitectureTests
{
    [Fact]
    public void NoSql_ComparesAColumnWithAListParameterAsIn()
    {
        // Arrange
        var root = ProjectReferenceRulesTests.FindRepositoryRoot();
        var files = SourceTreeFiles.Enumerate(Path.Combine(root, "src"), "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) is "node_modules" or "wwwroot");

        // Act
        var violations = files
            .SelectMany(file => FindViolations(File.ReadAllText(file)).Select(line => $"{Path.GetRelativePath(root, file).Replace('\\', '/')}:{line}"))
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        Assert.True(violations.Length == 0, "Use ListParameterSql.InList or NotInList (CrestApps.OrchardCore.YesSql.Core) instead of 'IN @list', which PostgreSQL refuses:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Theory]
    [InlineData("var sql = $\"{column} IN @Ids\";", 1)]
    [InlineData("var sql = $\"{column} not in @{name}values\";", 1)]
    [InlineData("    WHERE {column} IN @Types", 1)]
    [InlineData("var sql = $\"{column} IN (@First, @Second)\";", 0)]
    [InlineData("var sql = $\"{column} IN (SELECT 1)\";", 0)]
    [InlineData("/// On most databases the parameter of <c>IN @ids</c> is replaced.", 0)]
    [InlineData("// IN @ids", 0)]
    [InlineData("foreach (var item in @params)", 0)]
    public void TheScan_FindsAListParameter(string line, int expected)
        => Assert.Equal(expected, FindViolations(line).Count());

    private static IEnumerable<int> FindViolations(string source)
        => source.Split('\n')
            .Select((line, index) => (Line: line.TrimStart(), Number: index + 1))
            .Where(entry => !entry.Line.StartsWith("//", StringComparison.Ordinal) && !entry.Line.StartsWith("foreach", StringComparison.Ordinal) && ListParameter().IsMatch(entry.Line))
            .Select(entry => entry.Number);

    [GeneratedRegex(@"\bin\s+@[\w{]", RegexOptions.IgnoreCase)]
    private static partial Regex ListParameter();
}
