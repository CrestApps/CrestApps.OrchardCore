using CrestApps.OrchardCore.Orders;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Feeds;
using CrestApps.OrchardCore.Classifieds;
using CrestApps.OrchardCore.Classifieds.AI;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.AI;
using CrestApps.OrchardCore.Products;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The commerce tools of the follow-up to PR 1334 (issue #1412, M1 to M10) are registered by a startup of the feature they
/// belong to, which requires the AI Agent feature, with a title, a description and a category, can be picked on a
/// profile, and ask for approval as the issue's [A] marks say.
/// </summary>
public sealed class CommerceFollowUpToolRegistrationTests
{
    public static TheoryData<Type, string, string, bool> Tools => new()
    {
        // M1. Store setup.
        { typeof(ShippingSetupAIToolsStartup), ShippingConstants.Features.Shipping, SaveShippingMethodTool.TheName, false },
        { typeof(ShippingSetupAIToolsStartup), ShippingConstants.Features.Shipping, DeleteShippingMethodTool.TheName, true },
        { typeof(StoreEmailsAIToolsStartup), OrderConstants.Features.Orders, SaveStoreEmailTemplateTool.TheName, false },

        // M2. Sales channels and marketplace.
        { typeof(ProductFeedDetailsAIToolsStartup), ProductConstants.Feature.Feeds, SetProductFeedDetailsTool.TheName, false },
        { typeof(AgentFeedTargetsAIToolsStartup), AgenticCommerceConstants.Features.Feeds, SaveAgentFeedTargetTool.TheName, false },
        { typeof(ProductVendorAIToolsStartup), MarketplaceConstants.Feature, SetProductVendorTool.TheName, false },
        { typeof(ClassifiedListingAIToolsStartup), ClassifiedsConstants.Feature, SetClassifiedListingTool.TheName, false },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredByItsFeature_WithItsTextsAndApproval(Type startupType, string featureId, string toolName, bool requiresApproval)
    {
        // Arrange
        var tools = GetTools(startupType);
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

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType)
    {
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }
}
