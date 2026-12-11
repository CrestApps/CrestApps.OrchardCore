using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Carts;
using CrestApps.OrchardCore.Carts.AI;
using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.AI;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Reviews;
using CrestApps.OrchardCore.Reviews.AI;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The tools of commerce group B1 of the follow-up to PR 1334 (issue #1412: M4 to M8 and M10 in Orders, Checkout, Carts
/// and Reviews) are registered by a startup of the feature they belong to, which requires the AI Agent feature, with a
/// title, a description and a category, can be picked on a profile, and ask for approval as the issue's [A] marks say.
/// Only the storefront tools for guests are marked safe for anonymous callers.
/// </summary>
public sealed class CommerceFollowUpB1ToolRegistrationTests
{
    public static TheoryData<Type, string, string, bool> Tools => new()
    {
        // M10 and M5. Sales and checkout recovery.
        { typeof(SalesAndRecoveryAIToolsStartup), OrderConstants.Features.Orders, GetSalesSummaryTool.TheName, false },
        { typeof(SalesAndRecoveryAIToolsStartup), OrderConstants.Features.Orders, SendCheckoutRecoveryEmailTool.TheName, true },

        // M6. My orders.
        { typeof(MyOrdersAIToolsStartup), OrderConstants.Features.Orders, ListMyOrdersTool.TheName, false },
        { typeof(MyOrdersAIToolsStartup), OrderConstants.Features.Orders, GetMyOrderTool.TheName, false },
        { typeof(MyOrdersAIToolsStartup), OrderConstants.Features.Orders, DeclineMyQuoteTool.TheName, true },
        { typeof(MyOrdersAIToolsStartup), OrderConstants.Features.Orders, RequestQuoteTool.TheName, false },
        { typeof(MyOrderReturnsAIToolsStartup), OrderConstants.Features.Returns, RequestMyOrderReturnTool.TheName, false },
        { typeof(MyOrderReturnsAIToolsStartup), OrderConstants.Features.Returns, WithdrawMyOrderReturnTool.TheName, false },
        { typeof(WishlistAIToolsStartup), CartConstants.Features.Wishlists, ListMyWishlistTool.TheName, false },
        { typeof(WishlistAIToolsStartup), CartConstants.Features.Wishlists, UpdateMyWishlistTool.TheName, false },
        { typeof(ReviewSubmissionAIToolsStartup), ReviewsConstants.Feature, SubmitProductReviewTool.TheName, true },

        // M7. My payment methods.
        { typeof(MyPaymentMethodsAIToolsStartup), CheckoutConstants.Features.Area, ListMyPaymentMethodsTool.TheName, false },
        { typeof(MyPaymentMethodsAIToolsStartup), CheckoutConstants.Features.Area, UpdateMyPaymentMethodTool.TheName, true },

        // M8 and M4. Storefront shopper and coupon codes.
        { typeof(StoreOrderLookupAIToolsStartup), OrderConstants.Features.Orders, FindStoreOrderTool.TheName, false },
        { typeof(StoreOrderLookupAIToolsStartup), OrderConstants.Features.Orders, EmailStoreOrderLinksTool.TheName, true },
        { typeof(CouponCodeAIToolsStartup), CheckoutConstants.Features.Area, GetStoreDiscountLinkTool.TheName, false },
        { typeof(CouponCodeAIToolsStartup), CheckoutConstants.Features.Area, IssueCouponCodeTool.TheName, true },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredByItsFeature_WithItsTextsAndApproval(Type startupType, string featureId, string toolName, bool requiresApproval)
    {
        // Arrange
        var (tools, _) = Configure(startupType);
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
    [MemberData(nameof(Tools))]
    public void OnlyTheGuestStorefrontTools_AreSafeForAnonymousCallers(Type startupType, string featureId, string toolName, bool requiresApproval)
    {
        // Arrange
        _ = featureId;
        _ = requiresApproval;
        var (_, anonymous) = Configure(startupType);
        var forGuests = toolName is FindStoreOrderTool.TheName or EmailStoreOrderLinksTool.TheName or GetStoreDiscountLinkTool.TheName;

        // Act
        var safe = anonymous.IsSafe(toolName);

        // Assert
        Assert.Equal(forGuests, safe);
    }

    private static (IReadOnlyDictionary<string, AIToolDefinitionEntry> Tools, AnonymousAIToolOptions Anonymous) Configure(Type startupType)
    {
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return (provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools, provider.GetRequiredService<IOptions<AnonymousAIToolOptions>>().Value);
    }
}
