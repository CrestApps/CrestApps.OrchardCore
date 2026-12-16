using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Downloads;
using CrestApps.OrchardCore.Downloads.AI;
using CrestApps.OrchardCore.Inventory;
using CrestApps.OrchardCore.Inventory.AI;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.AI;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Subscriptions;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The tools commerce group A2 added in the follow-up to PR 1334 (issue #1412: M3 product parts, M6 and M7 self-service,
/// M8 stock alerts, M9 stock export) are registered by a startup of the feature they belong to, which requires the AI
/// Agent feature, with a title, a description and a category, can be picked on a profile, and ask for approval as the
/// issue's [A] marks say, and also when they set which roles a purchase gives. The product part tools also stop the generic content tool from changing their part.
/// </summary>
public sealed class CommerceFollowUpA2ToolRegistrationTests
{
    public static TheoryData<Type, string, string, bool> Tools => new()
    {
        // M3. Product parts.
        { typeof(ProductShippingAIToolsStartup), ShippingConstants.Features.Shipping, SetProductShippingDetailsTool.TheName, false },
        { typeof(ProductStockAIToolsStartup), InventoryConstants.Features.Inventory, SetProductStockTrackingTool.TheName, false },
        { typeof(ProductDownloadsAIToolsStartup), DownloadsConstants.Feature, SetProductDownloadLimitsTool.TheName, false },
        { typeof(ProductMembershipAIToolsStartup), MembershipsConstants.Feature, SetProductMembershipTool.TheName, true },
        { typeof(PlanEntitlementsAIToolsStartup), SubscriptionConstants.Features.Area, SetSubscriptionPlanEntitlementsTool.TheName, true },
        { typeof(SiteSetupAIToolsStartup), SubscriptionConstants.Features.Tenants, SetProductSiteSetupTool.TheName, false },

        // M6. My orders.
        { typeof(MyShipmentsAIToolsStartup), ShippingConstants.Features.Shipping, GetMyOrderShipmentsTool.TheName, false },
        { typeof(MyDownloadsAIToolsStartup), DownloadsConstants.Feature, ListMyDownloadsTool.TheName, false },
        { typeof(MySubscriptionsAIToolsStartup), SubscriptionConstants.Features.Area, ListMySubscriptionsTool.TheName, false },
        { typeof(MySubscriptionsAIToolsStartup), SubscriptionConstants.Features.Area, CancelMySubscriptionTool.TheName, true },
        { typeof(MyMembershipsAIToolsStartup), MembershipsConstants.Feature, ListMyMembershipsTool.TheName, false },

        // M7. My account.
        { typeof(MySitesAIToolsStartup), SubscriptionConstants.Features.Tenants, ListMySitesTool.TheName, false },

        // M8. Storefront shopper.
        { typeof(StockAlertsAIToolsStartup), InventoryConstants.Features.StockAlerts, SubscribeToStockAlertTool.TheName, false },

        // M9. Inventory.
        { typeof(ProductStockAIToolsStartup), InventoryConstants.Features.Inventory, ExportStockLevelsTool.TheName, false },
    };

    public static TheoryData<Type, string, string> Guards => new()
    {
        { typeof(ProductShippingAIToolsStartup), "ShippingPart", SetProductShippingDetailsTool.TheName },
        { typeof(ProductStockAIToolsStartup), "InventoryPart", SetProductStockTrackingTool.TheName },
        { typeof(ProductDownloadsAIToolsStartup), "DigitalFilesPart", SetProductDownloadLimitsTool.TheName },
        { typeof(ProductMembershipAIToolsStartup), "MembershipPart", SetProductMembershipTool.TheName },
        { typeof(PlanEntitlementsAIToolsStartup), "SubscriptionEntitlementPart", SetSubscriptionPlanEntitlementsTool.TheName },
        { typeof(SiteSetupAIToolsStartup), "TenantOnboardingPart", SetProductSiteSetupTool.TheName },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredByItsFeature_WithItsTextsAndApproval(Type startupType, string featureId, string toolName, bool requiresApproval)
    {
        // Arrange
        using var provider = Configure(startupType);
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = startupType.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        // Act
        var found = tools.TryGetValue(toolName, out var tool);

        // Assert
        Assert.True(found, $"The tool '{toolName}' is not registered by {startupType.Name}.");
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.False(string.IsNullOrWhiteSpace(tool.Category));
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(featureId, feature.FeatureName);
    }

    [Fact]
    public void PlanEntitlements_NeedTheRolesFeature_WhichRegistersTheirPart()
    {
        // Act
        var required = typeof(PlanEntitlementsAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Contains(OrchardCoreFeatureIds.Roles, required.RequiredFeatureNames);
    }

    [Theory]
    [MemberData(nameof(Guards))]
    public void ProductPartTool_GuardsItsPartFromTheGenericContentTool(Type startupType, string partName, string toolName)
    {
        // Arrange
        using var provider = Configure(startupType);

        // Act
        var guarded = provider.GetRequiredService<IOptions<AIContentPartGuardOptions>>().Value.Parts.TryGetValue(partName, out var guard);

        // Assert
        Assert.True(guarded, $"{startupType.Name} does not guard {partName}.");
        Assert.Contains(toolName, guard.ToolNames);
        Assert.False(string.IsNullOrWhiteSpace(guard.Reason));
    }

    private static ServiceProvider Configure(Type startupType)
    {
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
