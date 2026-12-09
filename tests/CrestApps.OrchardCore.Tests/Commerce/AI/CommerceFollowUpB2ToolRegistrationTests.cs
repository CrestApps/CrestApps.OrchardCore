using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.Marketing;
using CrestApps.OrchardCore.Marketing.AI;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.AI;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The marketing, point of sale and storefront cart tools of the follow-up to PR 1334 (issue #1412, M4, M5 and M8) are
/// registered by a startup of the feature they belong to, which requires the AI Agent feature, with a title, a description
/// and a category, can be picked on a profile, and ask for approval as the issue's [A] marks say: closing a shift,
/// emailing a receipt and refunding a sale.
/// </summary>
public sealed class CommerceFollowUpB2ToolRegistrationTests
{
    public static TheoryData<Type, string, string, bool> Tools => new()
    {
        // M4. Marketing.
        { typeof(MarketingCampaignsAIToolsStartup), MarketingConstants.Feature, SaveMarketingCampaignTool.TheName, false },
        { typeof(MarketingCampaignsAIToolsStartup), MarketingConstants.Feature, PreviewMarketingCampaignTool.TheName, false },
        { typeof(MarketingCampaignsAIToolsStartup), MarketingConstants.Feature, GetCampaignAudienceTool.TheName, false },

        // M5. Point of sale.
        { typeof(RegistersAIToolsStartup), PosConstants.Feature, SaveRegisterTool.TheName, false },
        { typeof(RegistersAIToolsStartup), PosConstants.Feature, OpenRegisterShiftTool.TheName, false },
        { typeof(RegistersAIToolsStartup), PosConstants.Feature, RecordRegisterCashMovementTool.TheName, false },
        { typeof(RegistersAIToolsStartup), PosConstants.Feature, CloseRegisterShiftTool.TheName, true },
        { typeof(RegistersAIToolsStartup), PosConstants.Feature, EmailPosReceiptTool.TheName, true },
        { typeof(RegistersAIToolsStartup), PosConstants.Feature, RefundPosSaleTool.TheName, true },

        // M8. Storefront shopper.
        { typeof(StoreCartLineAIToolsStartup), AgenticCommerceConstants.Features.AgenticCommerce, UpdateStoreCartLineTool.ToolName, false },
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

    [Theory]
    [InlineData(typeof(MarketingCampaignsAIToolsStartup), 3)]
    [InlineData(typeof(RegistersAIToolsStartup), 6)]
    [InlineData(typeof(StoreCartLineAIToolsStartup), 1)]
    public void EachStartup_RegistersOnlyItsTools(Type startupType, int expected)
    {
        // Act
        var tools = GetTools(startupType);

        // Assert
        Assert.Equal(expected, tools.Count);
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
