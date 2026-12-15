using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Another module integrates with Memberships (an observer, reading memberships or check-ins) by referencing
/// <c>CrestApps.OrchardCore.Memberships.Abstractions</c>, and <c>CrestApps.OrchardCore.Memberships.Core</c> when it
/// needs an implementation, never the Memberships module assembly. These tests keep the contracts in the Abstractions
/// assembly under their original namespaces, keep both libraries free of the module, and fail when code outside the
/// Memberships module compiles against the module assembly.
/// </summary>
public sealed class MembershipsAbstractionsArchitectureTests
{
    private const string ModuleAssembly = "CrestApps.OrchardCore.Memberships";

    private const string AbstractionsAssembly = "CrestApps.OrchardCore.Memberships.Abstractions";

    private const string CoreAssembly = "CrestApps.OrchardCore.Memberships.Core";

    public static TheoryData<Type> Contracts => new()
    {
        typeof(MembershipsConstants),
        typeof(MembershipsPermissions),
        typeof(Membership),
        typeof(MembershipCheckInResult),
        typeof(MembershipCheckInStatus),
        typeof(MembershipMember),
        typeof(MembershipPart),
        typeof(MembershipStatus),
        typeof(MembershipVisit),
        typeof(IMembershipObserver),
        typeof(IMembershipStore),
        typeof(IMembershipVisitStore),
    };

    public static TheoryData<Type> Implementations => new()
    {
        typeof(MembershipIndex),
        typeof(MembershipIndexProvider),
        typeof(MembershipPersonIndex),
        typeof(MembershipPersonIndexProvider),
        typeof(MembershipVisitIndex),
        typeof(MembershipVisitIndexProvider),
        typeof(MembershipCards),
        typeof(MembershipCheckInService),
        typeof(MembershipPeriods),
        typeof(MembershipService),
        typeof(MembershipStore),
        typeof(MembershipVisitStore),
    };

    [Theory]
    [MemberData(nameof(Contracts))]
    public void Contract_LivesInTheAbstractionsAssembly_UnderItsNamespace(Type type)
    {
        // Act
        var assembly = type.Assembly.GetName().Name;

        // Assert
        Assert.Equal(AbstractionsAssembly, assembly);
        Assert.StartsWith(ModuleAssembly, type.Namespace, StringComparison.Ordinal);
        Assert.DoesNotContain(".Abstractions", type.Namespace, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void Implementation_LivesInTheCoreAssembly_UnderItsNamespace(Type type)
    {
        // Act
        var assembly = type.Assembly.GetName().Name;

        // Assert
        Assert.Equal(CoreAssembly, assembly);
        Assert.StartsWith(ModuleAssembly, type.Namespace, StringComparison.Ordinal);
        Assert.DoesNotContain(".Core", type.Namespace, StringComparison.Ordinal);
    }

    [Fact]
    public void AbstractionsAndCore_NeverReferenceTheModule()
    {
        // Arrange
        var abstractions = Assembly.Load(AbstractionsAssembly);
        var core = Assembly.Load(CoreAssembly);

        // Act
        var abstractionsReferences = abstractions.GetReferencedAssemblies().Select(reference => reference.Name).ToList();
        var coreReferences = core.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

        // Assert
        Assert.DoesNotContain(ModuleAssembly, abstractionsReferences);
        Assert.DoesNotContain(CoreAssembly, abstractionsReferences);
        Assert.DoesNotContain(ModuleAssembly, coreReferences);
        Assert.Contains(AbstractionsAssembly, coreReferences);
    }

    [Fact]
    public void AbstractionsProject_ReferencesOnlyOtherAbstractions()
    {
        // Arrange
        var project = Path.Combine(
            ProjectReferenceRulesTests.FindRepositoryRoot(),
            "src",
            "Abstractions",
            AbstractionsAssembly,
            AbstractionsAssembly + ".csproj");

        // Act
        var others = ProjectReferenceRulesTests.ReadProjectReferenceNames(project)
            .Where(reference => !reference.EndsWith(".Abstractions", StringComparison.Ordinal))
            .ToList();

        // Assert
        Assert.True(File.Exists(project), $"The project '{project}' was not found.");
        Assert.True(others.Count == 0, $"{AbstractionsAssembly} references {string.Join(", ", others)}.");
    }

    [Fact]
    public void NoOtherBuiltAssembly_CompilesAgainstTheMembershipsModule()
    {
        // Arrange
        // The test project copies every assembly it references next to itself, every module and library of the suite
        // that Memberships could be used from included. The compiler drops a reference that nothing uses, so a reference
        // to the module assembly means code that uses one of its types.
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            ModuleAssembly,
            typeof(MembershipsAbstractionsArchitectureTests).Assembly.GetName().Name,
        };
        var assemblies = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll")
            .Where(path => !allowed.Contains(Path.GetFileNameWithoutExtension(path)))
            .ToList();

        // Act
        var users = assemblies
            .Where(ReferencesTheModule)
            .Select(Path.GetFileNameWithoutExtension)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(assemblies.Count > 100, $"Only {assemblies.Count} assemblies were found next to the tests; the scan no longer finds the build output.");
        Assert.True(users.Count == 0, $"These assemblies use types of the Memberships module assembly. Use {AbstractionsAssembly} (contracts and models) or {CoreAssembly} (stores, the membership and check-in services) instead: {string.Join(", ", users)}.");
    }

    private static bool ReferencesTheModule(string path)
    {
        using var stream = File.OpenRead(path);
        using var peReader = new PEReader(stream);

        if (!peReader.HasMetadata)
        {
            return false;
        }

        var metadata = peReader.GetMetadataReader();

        return metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .Any(name => string.Equals(name, ModuleAssembly, StringComparison.Ordinal));
    }
}
