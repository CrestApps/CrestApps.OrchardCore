using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Every startup that registers the provider of an index with decimal, double or float columns calls
/// <c>AddIndexNumberReading()</c>.
/// </summary>
/// <remarks>
/// SQLite keeps 995.00 as an integer and 224.68 as a floating-point number in the same column, and a query that loads both
/// index rows throws without that call. It works in every test whose amounts are all of one kind, and on the other
/// databases, so nothing else shows that it is missing.
/// </remarks>
public sealed partial class IndexNumberReadingArchitectureTests
{
    [Fact]
    public void EveryStartupWithSuchAnIndex_AddsTheNumberReading()
    {
        // Arrange
        var sources = ReadSources(ProjectReferenceRulesTests.FindRepositoryRoot());

        // Act
        var (indexes, violations) = Scan(sources);

        // Assert: the scan still finds the indexes, among them the one that stopped the charges.
        Assert.Contains("TransactionIndex", indexes);
        Assert.Contains("OpportunityIndex", indexes);
        Assert.Contains("WorkerLocationPingIndex", indexes);
        Assert.True(violations.Count == 0, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Theory]
    [InlineData("decimal", ".AddIndexProvider<AIndexProvider>().AddIndexNumberReading()", 0)]
    [InlineData("decimal", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("decimal?", ".AddScopedIndexProvider<Indexes.AIndexProvider>()", 1)]
    [InlineData("double?", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("float", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("int", ".AddIndexProvider<AIndexProvider>()", 0)]
    [InlineData("decimal", "", 1)]
    [InlineData("required decimal", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("virtual double", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("override float?", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("Nullable<decimal>", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("Decimal", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("System.Decimal?", ".AddIndexProvider<AIndexProvider>()", 1)]
    [InlineData("DecimalOptions", ".AddIndexProvider<AIndexProvider>()", 0)]
    [InlineData("decimal", ".AddIndexProvider<AIndexProvider>(); // .AddIndexNumberReading()", 1)]
    [InlineData("decimal", ".AddIndexProvider<AIndexProvider>() /* .AddIndexNumberReading() */", 1)]
    [InlineData("decimal", ".AddRoute(\"/files/*\").AddIndexProvider<AIndexProvider>().AddIndexNumberReading().AddTask(\"*/5 * * * *\")", 0)]
    public void TheScan_FindsAStartupThatDoesNot(string type, string registration, int expected)
    {
        // A guard whose only evidence is that it passes is a guard nobody has checked.
        var sources = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Named as no index has to be: what a provider maps is an index.
            ["ARow.cs"] = $"public sealed class ARow : MapIndex\n{{\n    public {type} Amount {{ get; set; }}\n}}",
            ["AIndexProvider.cs"] = "public sealed class AIndexProvider : IndexProvider<A>\n{\n    void Describe() => context.For<ARow>().Map(a => new ARow());\n}",

            // The second startup of the file adds it, which says nothing about the first.
            ["Startup.cs"] = $"public sealed class Startup : StartupBase\n{{\n    void ConfigureServices() => services{registration};\n}}\n\npublic sealed class OtherStartup : StartupBase\n{{\n    void ConfigureServices() => services.AddIndexNumberReading();\n}}",
        };

        // Act
        var (_, violations) = Scan(sources);

        // Assert
        Assert.Equal(expected, violations.Count);
    }

    private static (HashSet<string> Indexes, List<string> Violations) Scan(IReadOnlyDictionary<string, string> sources)
    {
        var classes = sources.SelectMany(source => ReadClasses(source.Key, WithoutComments(source.Value))).ToList();
        var providersByIndex = classes
            .Where(type => ProviderPattern().IsMatch(type.Body))
            .SelectMany(type => ForPattern().Matches(type.Body).Select(match => (Index: match.Groups["index"].Value, Provider: type)))
            .ToLookup(mapped => mapped.Index, mapped => mapped.Provider, StringComparer.Ordinal);
        var indexes = classes
            .Where(type => (providersByIndex.Contains(type.Name) || IndexPattern().IsMatch(type.Body)) && NumberPattern().IsMatch(type.Body))
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);
        var registrations = classes
            .SelectMany(type => RegistrationPattern().Matches(type.Body).Select(match => (Provider: match.Groups["provider"].Value, Startup: type)))
            .ToLookup(registration => registration.Provider, registration => registration.Startup, StringComparer.Ordinal);
        var violations = new List<string>();

        foreach (var index in indexes.Order(StringComparer.Ordinal))
        {
            if (!providersByIndex.Contains(index))
            {
                violations.Add($"'{index}' has decimal, double or float columns, and the provider that maps it wasn't found.");
            }

            foreach (var provider in providersByIndex[index].DistinctBy(provider => provider.Name))
            {
                var startups = registrations[provider.Name].ToList();

                if (startups.Count == 0)
                {
                    violations.Add($"'{index}' has decimal, double or float columns, and the registration of '{provider.Name}' wasn't found.");
                }

                violations.AddRange(startups
                    .Where(startup => !startup.Body.Contains(".AddIndexNumberReading()", StringComparison.Ordinal))
                    .Select(startup => $"{startup.Path}: '{startup.Name}' registers '{provider.Name}', whose '{index}' has decimal, double or float columns. Call services.AddIndexNumberReading() there: without it, reading rows whose amounts are whole and not whole throws on SQLite."));
            }
        }

        return (indexes, violations);
    }

    private static Dictionary<string, string> ReadSources(string repositoryRoot)
    {
        var separator = Path.DirectorySeparatorChar;

        return Directory
            .EnumerateFiles(Path.Combine(repositoryRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file =>
                !file.Contains($"{separator}obj{separator}", StringComparison.Ordinal) &&
                !file.Contains($"{separator}bin{separator}", StringComparison.Ordinal) &&
                !file.Contains($"{separator}node_modules{separator}", StringComparison.Ordinal))
            .Select(file => (Path: Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/'), Text: File.ReadAllText(file)))
            .Where(source => source.Text.Contains("Index", StringComparison.Ordinal))
            .ToDictionary(source => source.Path, source => source.Text, StringComparer.Ordinal);
    }

    // A commented-out call calls nothing. Texts are kept as they are, because routes and schedules hold /* and */ too.
    private static string WithoutComments(string source)
        => TextOrCommentPattern().Replace(source, match => match.Value.StartsWith('/') ? string.Empty : match.Value);

    // Each class with the text up to the next one: enough for indexes, their providers and startups, which nest no classes.
    private static IEnumerable<SourceClass> ReadClasses(string path, string source)
    {
        var matches = ClassPattern().Matches(source);

        for (var position = 0; position < matches.Count; position++)
        {
            var start = matches[position].Index;
            var end = position + 1 < matches.Count ? matches[position + 1].Index : source.Length;

            yield return new SourceClass(path, matches[position].Groups["name"].Value, source[start..end]);
        }
    }

    [GeneratedRegex(@"^[ \t]*(?:(?:public|internal|private|protected|sealed|abstract|static|partial)\s+)*class\s+(?<name>\w+)", RegexOptions.Multiline)]
    private static partial Regex ClassPattern();

    [GeneratedRegex(@"\bpublic\s+(?:(?:required|virtual|override|sealed|new)\s+)*(?:(?:System\.)?Nullable<\s*)?(?:decimal|double|float|(?:System\.)?(?:Decimal|Double|Single))\s*[?>]?\s+\w+\s*\{\s*get")]
    private static partial Regex NumberPattern();

    // An index whose provider can't be found, such as one that maps a type parameter, is reported rather than passed over.
    [GeneratedRegex(@"^[^{:]*:\s*(?:\w+\.)*(?:MapIndex|ReduceIndex|\w+ItemIndex)\b")]
    private static partial Regex IndexPattern();

    [GeneratedRegex(@":\s*(?:Scoped)?IndexProvider<")]
    private static partial Regex ProviderPattern();

    [GeneratedRegex(@"\.For<(?:\w+\.)*(?<index>\w+)>\(")]
    private static partial Regex ForPattern();

    [GeneratedRegex("\"\"\"[\\s\\S]*?\"\"\"|@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\\\r\\n])*\"|'(?:\\\\.|[^'\\\\\\r\\n])'|//[^\\r\\n]*|/\\*[\\s\\S]*?\\*/")]
    private static partial Regex TextOrCommentPattern();

    [GeneratedRegex(@"\.Add(?:Scoped)?IndexProvider<(?:\w+\.)*(?<provider>\w+)>\(\)")]
    private static partial Regex RegistrationPattern();

    private sealed record SourceClass(string Path, string Name, string Body);
}
