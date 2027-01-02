using System.IO;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Inventory runs without the store (decision D-23, <c>docs/engineering/psa/inventory-decoupling.md</c>): neither the
/// Inventory nor the Products manifest depends on the storefront Commerce feature, and every use of the Orders module's
/// types in the Inventory module sits in the order integration, which only the startup marked
/// <c>[RequireFeatures(Orders)]</c> registers.
/// </summary>
public sealed class InventoryStorefrontIndependenceTests
{
    private const string InventoryModule = "src/Modules/CrestApps.OrchardCore.Inventory";

    // The order integration: the handler of order events, the cart holds read through IOrderStore only when the Orders
    // feature registers it, the fulfillment location provider, the payment gate that CheckoutStartup registers only with
    // Orders and Checkout on, the serial numbers of orders and shipments (registered by OrdersStartup, and with Shipping
    // by OrderShippingStartup), and the startups that register them.
    private static readonly string[] _orderIntegrationFiles =
    [
        "CheckoutStartup.cs",
        "OrderShippingStartup.cs",
        "OrderTrackingStartup.cs",
        "OrdersStartup.cs",
        "Handlers/InventoryHoldPaymentGate.cs",
        "Handlers/InventoryOrderEventHandler.cs",
        "Services/InventoryAvailabilityProvider.cs",
        "Services/InventoryLocationService.cs",
        "Tracking/SerialSales.cs",
        "Tracking/SerialSalesHandlers.cs",
    ];

    public static TheoryData<string> Manifests => new()
    {
        "src/Modules/CrestApps.OrchardCore.Inventory/Manifest.cs",
        "src/Modules/CrestApps.OrchardCore.Products/Manifest.cs",
    };

    [Theory]
    [MemberData(nameof(Manifests))]
    public void Manifest_DoesNotDependOnTheStorefrontCommerceFeature(string relativePath)
    {
        // Arrange
        var path = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));

        // Act
        var source = File.ReadAllText(path);

        // Assert
        Assert.DoesNotContain("CommerceConstants.Features.Area", source, StringComparison.Ordinal);
        Assert.Contains("CommerceConstants.Features.Foundation", source, StringComparison.Ordinal);
    }

    [Fact]
    public void OrdersTypes_AreUsedOnlyByTheOrderIntegration()
    {
        // Arrange
        var root = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), InventoryModule.Replace('/', Path.DirectorySeparatorChar));

        // Act
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path).Contains("CrestApps.OrchardCore.Orders", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Except(_orderIntegrationFiles, StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(offenders.Count == 0, $"These Inventory files use the Orders module's types outside the order integration: {string.Join(", ", offenders)}. Put order code in OrdersStartup ([RequireFeatures(Orders)]).");
    }

    [Fact]
    public void OrderServices_AreRegisteredOnlyByTheOrdersStartup()
    {
        // Arrange
        var root = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), InventoryModule.Replace('/', Path.DirectorySeparatorChar));

        // Act
        var registering = Directory.EnumerateFiles(root, "*Startup.cs")
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), cancellationToken: TestContext.Current.CancellationToken))
            .SelectMany(tree => tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>())
            .Where(type => type.ToString().Contains("IOrderEventHandler", StringComparison.Ordinal) ||
                type.ToString().Contains("IFulfillmentLocationProvider", StringComparison.Ordinal) ||
                type.ToString().Contains("ExpiredStockHoldsBackgroundTask", StringComparison.Ordinal))
            .ToList();

        // Assert
        var startup = Assert.Single(registering);
        Assert.Equal("OrdersStartup", startup.Identifier.Text);
        Assert.Contains(startup.AttributeLists.SelectMany(list => list.Attributes), attribute => attribute.ToString() == "RequireFeatures(OrderConstants.Features.Orders)");
    }
}
