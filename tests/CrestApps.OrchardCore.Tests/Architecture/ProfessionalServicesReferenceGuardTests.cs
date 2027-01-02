using System.IO;
using System.Xml.Linq;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Keeps the professional services suite on top of the building blocks, never under them: no project outside <c>CrestApps.OrchardCore.ProfessionalServices</c>
/// and its <c>CrestApps.OrchardCore.ProfessionalServices.*</c> projects references one inside, by project or by package. The professional services projects
/// compose Tickets, Agreements, Invoicing, Approvals and the rest; a building block that reached into them could not be
/// used without the suite. Test projects may reference them, and so may the Targets projects under <c>src/Targets</c>,
/// which only bundle every module into one package.
/// </summary>
public sealed class ProfessionalServicesReferenceGuardTests
{
    private const string ProfessionalServicesName = "CrestApps.OrchardCore.ProfessionalServices";

    [Fact]
    public void NoProjectOutsideProfessionalServices_ReferencesAProfessionalServicesProject()
    {
        // Arrange
        var projects = FindSourceProjects();

        // Act
        var offenders = projects
            .Where(project => !IsProfessionalServices(project.Name))
            .SelectMany(project => project.References.Where(IsProfessionalServices).Select(reference => $"{project.Name} -> {reference}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(projects.Count > 150, $"Only {projects.Count} projects were found under src; the scan no longer matches the repository layout.");
        Assert.True(offenders.Count == 0,
            "Only professional services projects may reference professional services projects. Move what the referencing project needs into the building block that owns the concept " +
            "(see docs/engineering/building-blocks.md), and let the professional services project depend on it. Offending references: " + string.Join(", ", offenders) + ".");
    }

    [Theory]
    [InlineData("CrestApps.OrchardCore.ProfessionalServices", true)]
    [InlineData("CrestApps.OrchardCore.ProfessionalServices.Core", true)]
    [InlineData("CrestApps.OrchardCore.ProfessionalServices.Abstractions", true)]
    [InlineData("CrestApps.OrchardCore.Payroll", false)]
    [InlineData("CrestApps.OrchardCore.ProfessionalServicesReports", false)]
    public void AProfessionalServicesProject_IsTheSuiteOrOneOfItsDottedProjects(string name, bool expected)
    {
        // Act
        var actual = IsProfessionalServices(name);

        // Assert
        Assert.Equal(expected, actual);
    }

    private static bool IsProfessionalServices(string name)
        => string.Equals(name, ProfessionalServicesName, StringComparison.Ordinal) || name.StartsWith(ProfessionalServicesName + ".", StringComparison.Ordinal);

    private static List<(string Name, IReadOnlyList<string> References)> FindSourceProjects()
    {
        var sourceRoot = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src");
        var projects = new List<(string Name, IReadOnlyList<string> References)>();

        foreach (var path in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            if (IsBuildOutput(path) || IsTargets(sourceRoot, path))
            {
                continue;
            }

            var packages = XDocument.Load(path)
                .Descendants("PackageReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Where(name => !string.IsNullOrEmpty(name));

            projects.Add((Path.GetFileNameWithoutExtension(path), [.. ProjectReferenceRulesTests.ReadProjectReferenceNames(path), .. packages]));
        }

        return projects;
    }

    // The Targets projects bundle every module, the professional services ones included, into the package a site references.
    private static bool IsTargets(string sourceRoot, string path)
        => Path.GetRelativePath(sourceRoot, path).StartsWith("Targets" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool IsBuildOutput(string path)
        => path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
            path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
            path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
}
