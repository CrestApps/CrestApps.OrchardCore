using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Another module integrates with Bookings (a handler, a slot filter, a price provider, reading bookings) by referencing
/// <c>CrestApps.OrchardCore.Bookings.Abstractions</c>, and <c>CrestApps.OrchardCore.Bookings.Core</c> when it needs an
/// implementation, never the Bookings module assembly. These tests keep the contracts in the Abstractions assembly under
/// their original namespaces, keep both libraries free of the module, and fail when code outside the Bookings module
/// compiles against the module assembly.
/// </summary>
public sealed class BookingsAbstractionsArchitectureTests
{
    private const string ModuleAssembly = "CrestApps.OrchardCore.Bookings";

    private const string AbstractionsAssembly = "CrestApps.OrchardCore.Bookings.Abstractions";

    private const string CoreAssembly = "CrestApps.OrchardCore.Bookings.Core";

    public static TheoryData<Type> Contracts => new()
    {
        typeof(BookingsConstants),
        typeof(BookingsPermissions),
        typeof(Booking),
        typeof(BookingBalance),
        typeof(BookingBalanceStatus),
        typeof(BookingCancellationTier),
        typeof(BookingChangeMarker),
        typeof(BookingKind),
        typeof(BookingOccupancy),
        typeof(BookingOpeningHours),
        typeof(BookingPart),
        typeof(BookingPaymentKind),
        typeof(BookingSlot),
        typeof(BookingStatus),
        typeof(BookingPaymentContext),
        typeof(BookingPriceContext),
        typeof(BookingQuery),
        typeof(BookingSavingContext),
        typeof(IBookingBalanceStore),
        typeof(IBookingHandler),
        typeof(IBookingPaymentHandler),
        typeof(IBookingPriceProvider),
        typeof(IBookingReservationHandler),
        typeof(IBookingSlotFilter),
        typeof(IBookingSlotStore),
        typeof(IBookingStore),
    };

    public static TheoryData<Type> Implementations => new()
    {
        typeof(BookingBalanceIndex),
        typeof(BookingBalanceIndexProvider),
        typeof(BookingIndex),
        typeof(BookingIndexProvider),
        typeof(BookingSlotIndex),
        typeof(BookingSlotIndexProvider),
        typeof(BookingBalanceStore),
        typeof(BookingCapacityService),
        typeof(BookingPriceRequest),
        typeof(BookingPricing),
        typeof(BookingSchedule),
        typeof(BookingSlotStore),
        typeof(BookingStore),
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
    public void NoOtherBuiltAssembly_CompilesAgainstTheBookingsModule()
    {
        // Arrange
        // The test project copies every assembly it references next to itself, every module and library of the suite
        // that Bookings could be used from included. The compiler drops a reference that nothing uses, so a reference
        // to the module assembly means code that uses one of its types.
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            ModuleAssembly,
            typeof(BookingsAbstractionsArchitectureTests).Assembly.GetName().Name,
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
        Assert.True(users.Count == 0, $"These assemblies use types of the Bookings module assembly. Use {AbstractionsAssembly} (contracts and models) or {CoreAssembly} (stores, schedule, capacity, pricing) instead: {string.Join(", ", users)}.");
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
