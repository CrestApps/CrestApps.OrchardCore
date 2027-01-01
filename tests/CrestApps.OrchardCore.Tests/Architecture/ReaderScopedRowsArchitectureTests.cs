using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// SEC-A12: a scheduled report view keeps the rows its owner read. A data set whose rows depend on the reader says so with
/// <c>ReportRowScope.MarkRestricted</c>, or by overriding <c>RestrictAsync</c>, which does it; otherwise the view gives the
/// owner's rows to every reader. Nothing at run time tells a data set that forgot, so this guard reads the code: a read that
/// looks at the reader has to say it. Every class is judged on its own, and so is every method that takes a query, whatever
/// its name: a data set that says it does not speak for the one beside it in the same file.
/// </summary>
public sealed partial class ReaderScopedRowsArchitectureTests
{
    // Reads that look at the reader only to give all of the rows or none, or that hand the query on to data sets that say it
    // themselves.
    private static readonly HashSet<string> _allOrNothing = new(StringComparer.Ordinal)
    {
        // Whether the reader may use the whole connected data set.
        "src/Core/CrestApps.OrchardCore.DataConnectors.Core/DataSources/ConnectedDataSource.cs: ConnectedDataSource",
        "src/Core/CrestApps.OrchardCore.DataConnectors.Core/DataSources/ImportedDataSource.cs: ImportedDataSource",

        // Whether the reader may read the data set, which then reads the same query and marks it.
        "src/Modules/CrestApps.OrchardCore.Surveys/DataSources/SurveysDataSource.cs: SurveysDataSource",
        "src/Modules/CrestApps.OrchardCore.Tickets/Reports/DataSources/TicketCategoriesReportDataSet.cs: TicketCategoriesReportDataSet",
    };

    // The data sets that narrow the index they read, or load names before they do, and give every reader the same rows. A
    // stored result of theirs goes to everybody who may read the data set, so add one here only after checking that neither
    // its rows nor its fields ever depend on who reads it.
    private static readonly HashSet<string> _sameRowsForEveryReader = new(StringComparer.Ordinal)
    {
        "src/Modules/CrestApps.OrchardCore.Accounts.B2B/Reports/DataSources/B2BAccountsReportDataSet.cs: B2BAccountsReportDataSet",
        "src/Modules/CrestApps.OrchardCore.Accounts.B2B/Reports/DataSources/B2BBuyersReportDataSet.cs: B2BBuyersReportDataSet",
        "src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/DataSources/DataSets/AgentStateChangeReportDataSet.cs: AgentStateChangeReportDataSet",
        "src/Modules/CrestApps.OrchardCore.Learning/Reports/LearningCompletionsReportDataSet.cs: LearningCompletionsReportDataSet",
        "src/Modules/CrestApps.OrchardCore.Learning/Reports/LearningCourseStaffReportDataSet.cs: LearningCourseStaffReportDataSet",
        "src/Modules/CrestApps.OrchardCore.Staff/Reports/StaffReports.cs: StaffMembersReportDataSet",
    };

    [Fact]
    public void ADataSetThatReadsItsReader_SaysItsRowsAreTheReadersOwn()
    {
        // Arrange
        var reads = 0;
        var violations = new List<string>();
        var stale = new HashSet<string>(_allOrNothing, StringComparer.Ordinal);

        // Act
        foreach (var file in Ratchet.EnumerateFiles("src"))
        {
            var source = Ratchet.ReadAllText(file);

            if (!source.Contains(nameof(global::OrchardCore.DataSources.DataSourceQuery), StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var (name, found, unmarked) in ReadClasses(source).Select(CountReads))
            {
                reads += found;

                if (unmarked > 0 && !stale.Remove($"{file.RelativePath}: {name}"))
                {
                    violations.Add($"{file.RelativePath}: {name}: {unmarked}");
                }
            }
        }

        // Assert
        Assert.True(reads >= 20, $"Only {reads} reads that look at the reader were found; the scan no longer matches the code.");
        Assert.True(
            violations.Count == 0,
            $"These data sets read who the reader is, but never say their rows depend on it. Call ReportRowScope.MarkRestricted(query.Context) at the start of the read, or override RestrictAsync: {string.Join(", ", violations)}");
        Assert.True(stale.Count == 0, $"Remove these from {nameof(_allOrNothing)}, they no longer look at the reader without saying so: {string.Join(", ", stale)}");
    }

    [Fact]
    public void ADataSetThatSaysItsRowsAreTheSameForEveryReader_NeverLooksAtTheReader()
    {
        // Arrange
        var found = new List<string>();
        var violations = new List<string>();

        // Act
        foreach (var file in Ratchet.EnumerateFiles("src"))
        {
            var source = Ratchet.ReadAllText(file);

            if (!source.Contains("RowsDependOnReader", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var type in ReadClasses(source).Where(type => SaysSameRows().IsMatch(type.Body)))
            {
                found.Add($"{file.RelativePath}: {type.Name}");

                if (LooksAtTheReader(type.Body))
                {
                    violations.Add($"{file.RelativePath}: {type.Name}");
                }
            }
        }

        // Assert
        Assert.Equal(_sameRowsForEveryReader.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
        Assert.True(violations.Count == 0, $"These data sets say every reader gets the same rows, but their read uses the reader: {string.Join(", ", violations)}");
    }

    [Theory]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { var scope = Get(query?.Context?.User); }", 1)]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { ReportRowScope.MarkRestricted(query?.Context); var scope = Get(query?.Context?.User); }", 0)]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { var scope = Get(query.Context); } RestrictAsync(DataSourceContext context) { }", 0)]
    [InlineData("LoadAsync(DataSourceQuery query, CancellationToken token) { return All(); } CanReadAsync(DataSourceContext context) { return Get(context.User); }", 0)]
    [InlineData("LoadAsync(DataSourceQuery query) { ReportRowScope.MarkRestricted(query.Context); } } class Second { LoadAsync(DataSourceQuery query) { Get(query.Context); }", 1)]
    [InlineData("override Task RestrictAsync(DataSourceContext context) { } } class Second { LoadAsync(DataSourceQuery query) { Get(query.Context); }", 1)]
    [InlineData("ReadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken token = default) { Get(query.Context); }", 1)]
    [InlineData("IAsyncEnumerable<Row> OthersAsync(string name, DataSourceQuery request) { Get(request.Context); }", 1)]
    [InlineData("ReadAsync(DataSourceQuery query) => Get(query.Context);", 1)]
    [InlineData("ReadAsync(DataSourceQuery query) => Get(query.Fields); Other(Thing query) { Get(query.Context); }", 0)]
    [InlineData("bool RowsDependOnReader => false; override Task RestrictAsync(DataSourceContext context) { } LoadAsync(DataSourceQuery query) { Get(query.Context); }", 1)]
    public void TheRule_RecognizesTheReadItIsLookingFor(string members, int unmarked)
        => Assert.Equal(unmarked, ReadClasses($"class First {{ {members} }}").Sum(type => CountReads(type).Unmarked));

    [Theory]
    [InlineData("override Task RestrictAsync(DataSourceContext context, CancellationToken token) { return All(rows => rows.Where(index => index.Published)); }", false)]
    [InlineData("override async Task RestrictAsync(DataSourceContext context, CancellationToken token) { var restrict = await base.RestrictAsync(context, token); return restrict; }", false)]
    [InlineData("override async Task RestrictAsync(DataSourceContext context, CancellationToken token) { if (await Allowed(context?.User)) { return null; } return All(); }", true)]
    [InlineData("override async Task RestrictAsync(DataSourceContext reader, CancellationToken token) { return Of(await _access.IdsAsync(reader)); }", true)]
    [InlineData("override Task RestrictAsync(DataSourceContext context, CancellationToken token) { return All(); } LoadAsync(DataSourceQuery query) { Get(query.Context); }", true)]
    public void TheRule_RecognizesAReadThatUsesTheReader(string members, bool expected)
        => Assert.Equal(expected, LooksAtTheReader(members));

    private static (string Name, int Found, int Unmarked) CountReads((string Name, string Body) type)
    {
        var restricts = !SaysSameRows().IsMatch(type.Body) &&
            (type.Body.Contains("RestrictAsync(DataSourceContext", StringComparison.Ordinal) || RestrictOverride().IsMatch(type.Body));
        var found = 0;
        var unmarked = 0;

        foreach (var body in ReadersOfTheQuery(type.Body))
        {
            found++;

            if (!restricts && !body.Contains("MarkRestricted(", StringComparison.Ordinal))
            {
                unmarked++;
            }
        }

        return (type.Name, found, unmarked);
    }

    // The bodies of the methods that take a query and look at its reader.
    private static IEnumerable<string> ReadersOfTheQuery(string code)
        => MethodsTaking(code, QueryParameter()).Where(method => Regex.IsMatch(method.Body, $@"\b{method.Parameter}\??\.Context\b")).Select(method => method.Body);

    // Whether the read of a class uses who the reader is: its query's context, or the context RestrictAsync is given, other
    // than to hand it to the default one, which reads every row.
    private static bool LooksAtTheReader(string code)
        => ReadersOfTheQuery(code).Any() ||
            MethodsTaking(code, RestrictParameter()).Any(method =>
                Regex.IsMatch(Regex.Replace(method.Body, $@"\bbase\.RestrictAsync\(\s*{method.Parameter}\b", string.Empty), $@"\b{method.Parameter}\b"));

    private static IEnumerable<(string Parameter, string Body)> MethodsTaking(string code, Regex declaration)
    {
        foreach (Match method in declaration.Matches(code))
        {
            var start = method.Index + method.Length;
            var end = method.Value.EndsWith('{')
                ? CSharpSourceMask.FindClosing(code, start - 1)
                : code.IndexOf(';', start);

            yield return (method.Groups["parameter"].Value, code[start..(end < 0 ? code.Length : end)]);
        }
    }

    // Each class with its own members only: a nested class is a class of its own.
    private static List<(string Name, string Body)> ReadClasses(string source)
    {
        var code = CSharpSourceMask.CommentsAndLiterals(source);
        var classes = new List<(string Name, int Open, int Close)>();

        foreach (Match declaration in ClassDeclaration().Matches(code))
        {
            var open = code.IndexOf('{', declaration.Index + declaration.Length);
            var semicolon = code.IndexOf(';', declaration.Index + declaration.Length);

            if (open >= 0 && (semicolon < 0 || semicolon > open))
            {
                classes.Add((declaration.Groups["name"].Value, open, CSharpSourceMask.FindClosing(code, open)));
            }
        }

        return classes.ConvertAll(type =>
        {
            var body = code[(type.Open + 1)..type.Close].ToCharArray();

            foreach (var nested in classes.Where(other => other.Open > type.Open && other.Close < type.Close))
            {
                Array.Fill(body, ' ', nested.Open - type.Open - 1, nested.Close - nested.Open + 1);
            }

            return (type.Name, new string(body));
        });
    }

    [GeneratedRegex(@"\bclass\s+(?<name>\w+)")]
    private static partial Regex ClassDeclaration();

    // Any method that takes a query, with a block or an expression for a body.
    [GeneratedRegex(@"\b\w+\s*(?:<[^<>()]*>)?\s*\((?:[^()]*[\s,\]])?DataSourceQuery\s+(?<parameter>\w+)[^()]*\)[^{};=]*(?:\{|=>)")]
    private static partial Regex QueryParameter();

    [GeneratedRegex(@"\bRestrictAsync\s*\(\s*DataSourceContext\s+(?<parameter>\w+)[^()]*\)\s*(?:\{|=>)")]
    private static partial Regex RestrictParameter();

    [GeneratedRegex(@"\boverride\b[^;{]*\bRestrictAsync\s*\(")]
    private static partial Regex RestrictOverride();

    [GeneratedRegex(@"\bRowsDependOnReader\s*=>\s*false\b")]
    private static partial Regex SaysSameRows();
}
