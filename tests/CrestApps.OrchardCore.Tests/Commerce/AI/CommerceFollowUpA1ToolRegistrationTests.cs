using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Fundraising;
using CrestApps.OrchardCore.Fundraising.AI;
using CrestApps.OrchardCore.Markets;
using CrestApps.OrchardCore.Markets.AI;
using CrestApps.OrchardCore.Products;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The catalog, markets and fundraising tools of commerce group A1 (issue #1412, M3, M6 and M8) are registered by a startup
/// of the feature they belong to, which requires the AI Agent feature, with a title, a description and a category, can be
/// picked on a profile, and ask for approval as the issue's [A] marks say. The same startups leave the parts those tools
/// own out of the generic content tool (FW5), naming the tools.
/// </summary>
public sealed class CommerceFollowUpA1ToolRegistrationTests
{
    public static TheoryData<Type, string, string, bool> Tools => new()
    {
        { typeof(CatalogAIToolsStartup), ProductConstants.Feature.ModuleId, GetProductTool.TheName, false },
        { typeof(CatalogAIToolsStartup), ProductConstants.Feature.ModuleId, SaveProductTool.TheName, true },
        { typeof(CatalogAIToolsStartup), ProductConstants.Feature.ModuleId, SetProductStatusTool.TheName, true },
        { typeof(CatalogAIToolsStartup), ProductConstants.Feature.ModuleId, SaveProductPlansTool.TheName, false },
        { typeof(CatalogAIToolsStartup), ProductConstants.Feature.ModuleId, SetProductPriceTiersTool.TheName, false },
        { typeof(CatalogAIToolsStartup), ProductConstants.Feature.ModuleId, SetProductAddOnsTool.TheName, false },
        { typeof(ProductBundlesAIToolsStartup), ProductConstants.Feature.Bundles, SetProductBundleItemsTool.TheName, false },
        { typeof(GroupedProductsAIToolsStartup), ProductConstants.Feature.Grouped, SetGroupedProductsTool.TheName, false },
        { typeof(ProductRecommendationsAIToolsStartup), ProductConstants.Feature.Recommendations, SetProductRecommendationsTool.TheName, false },
        { typeof(MarketsShopAIToolsStartup), MarketsConstants.Feature, SetProductMarketsTool.TheName, false },
        { typeof(MarketsShopAIToolsStartup), MarketsConstants.Feature, SetStoreMarketTool.TheName, false },
        { typeof(FundraisingCampaignAIToolsStartup), FundraisingConstants.Feature, SaveFundraisingCampaignSettingsTool.TheName, false },
        { typeof(FundraisingCampaignAIToolsStartup), FundraisingConstants.Feature, ListMyDonationsTool.TheName, false },
    };

    public static TheoryData<Type, string, string> Guards => new()
    {
        { typeof(CatalogAIToolsStartup), "ProductPart", SaveProductTool.TheName },
        { typeof(CatalogAIToolsStartup), "ProductPricePart", SaveProductPlansTool.TheName },
        { typeof(CatalogAIToolsStartup), "ProductVariantsPart", SaveProductVariantsTool.TheName },
        { typeof(ProductBundlesAIToolsStartup), "ProductBundlePart", SetProductBundleItemsTool.TheName },
        { typeof(GroupedProductsAIToolsStartup), "ProductGroupPart", SetGroupedProductsTool.TheName },
        { typeof(ProductRecommendationsAIToolsStartup), "ProductRecommendationsPart", SetProductRecommendationsTool.TheName },
        { typeof(ProductFeedPartGuardStartup), "ProductFeedPart", SetProductFeedDetailsTool.TheName },
        { typeof(MarketsShopAIToolsStartup), "ProductMarketsPart", SetProductMarketsTool.TheName },
        { typeof(FundraisingCampaignAIToolsStartup), "FundraisingCampaignPart", SaveFundraisingCampaignSettingsTool.TheName },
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

    [Theory]
    [MemberData(nameof(Guards))]
    public void Part_IsLeftToItsTools_ByTheStartupOfItsFeature(Type startupType, string partName, string toolName)
    {
        // Arrange
        using var provider = Configure(startupType);

        // Act
        var found = provider.GetRequiredService<IOptions<AIContentPartGuardOptions>>().Value.Parts.TryGetValue(partName, out var guard);

        // Assert
        Assert.True(found, $"{startupType.Name} does not guard {partName}.");
        Assert.Contains(toolName, guard.ToolNames);
        Assert.False(string.IsNullOrWhiteSpace(guard.Reason));
        Assert.Contains(AIFeatureIds.Agent, startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single().RequiredFeatureNames);
    }

    [Fact]
    public void TheProductPartGuard_NamesEveryToolThatChangesTheProductPart()
    {
        // Arrange
        using var provider = Configure(typeof(CatalogAIToolsStartup));

        // Act
        var guard = provider.GetRequiredService<IOptions<AIContentPartGuardOptions>>().Value.Parts["ProductPart"];

        // Assert
        Assert.Equal([SaveProductTool.TheName, UpdateProductPricingTool.TheName, SetProductPriceTiersTool.TheName, SetProductAddOnsTool.TheName], guard.ToolNames);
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
