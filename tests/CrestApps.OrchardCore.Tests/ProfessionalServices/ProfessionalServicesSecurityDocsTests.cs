using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The professional services threat models and ASVS checklists (WP16-T01, T02) prove each control with a test named in full. A renamed or
/// deleted test would leave a claim without proof, so every test the documents name must still exist: its namespace,
/// its class and, for a method, the method.
/// </summary>
public sealed partial class ProfessionalServicesSecurityDocsTests
{
    [Fact]
    public void EveryTestTheSecurityDocumentsName_Exists()
    {
        // Arrange
        var root = FindRoot();
        var documents = Directory.EnumerateFiles(Path.Combine(root, "docs", "engineering", "psa", "security"), "*.md", SearchOption.AllDirectories).ToList();
        var sources = SourceTreeFiles.Enumerate(Path.Combine(root, "tests"), "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) is "node_modules")
            .Select(File.ReadAllText)
            .ToList();
        var classes = new Dictionary<(string Namespace, string Class), List<string>>();

        foreach (var source in sources)
        {
            var namespaceName = NamespaceDeclaration().Match(source) is { Success: true } match ? match.Groups["name"].Value : null;

            if (namespaceName is null)
            {
                continue;
            }

            foreach (Match declaration in ClassDeclaration().Matches(source))
            {
                var key = (namespaceName, declaration.Groups["name"].Value);

                if (!classes.TryGetValue(key, out var bodies))
                {
                    classes[key] = bodies = [];
                }

                bodies.Add(source);
            }
        }

        // Act
        var cited = documents
            .SelectMany(document => TestName().Matches(File.ReadAllText(document)).Select(match => (Document: Path.GetFileName(document), Name: match.Value)))
            .Distinct()
            .ToList();
        var missing = new List<string>();

        foreach (var (document, name) in cited)
        {
            var parts = name.Split('.');
            var isClass = parts[^1].EndsWith("Tests", StringComparison.Ordinal);
            var className = isClass ? parts[^1] : parts[^2];
            var namespaceName = string.Join('.', isClass ? parts[..^1] : parts[..^2]);

            if (!classes.TryGetValue((namespaceName, className), out var bodies))
            {
                missing.Add($"{document}: {name} (no class {className} in {namespaceName})");
            }
            else if (!isClass && !bodies.Any(body => Regex.IsMatch(body, $@"\b{Regex.Escape(parts[^1])}\s*\(", RegexOptions.None, TimeSpan.FromSeconds(1))))
            {
                missing.Add($"{document}: {name} (no method {parts[^1]})");
            }
        }

        // Assert
        Assert.True(cited.Count > 100, $"The security documents name only {cited.Count} tests; the scan is probably broken.");
        Assert.True(missing.Count == 0, $"The security documents name tests that do not exist:\n{string.Join("\n", missing)}");
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return directory.FullName;
    }

    // A full test name: a namespace with a "Tests" segment, then the class and usually the method.
    [GeneratedRegex(@"\bCrestApps\.OrchardCore(?:\.[A-Za-z0-9]+)*?\.[A-Za-z0-9]*Tests(?:\.[A-Za-z_][A-Za-z0-9_]*)+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TestName();

    [GeneratedRegex(@"^namespace\s+(?<name>[A-Za-z0-9_.]+)\s*[;{]", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamespaceDeclaration();

    [GeneratedRegex(@"\bclass\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ClassDeclaration();
}
