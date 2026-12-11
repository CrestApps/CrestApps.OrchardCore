using CrestApps.Core.AI;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders;

/// <summary>
/// Registers the signed-in buyer's own order tools whenever the Orders and AI features are on. Each needs
/// <c>ViewOwnOrders</c>, as the storefront account's Orders page does, acts only for the caller and finds only their own
/// orders. Declining a quote cancels it for good, so it asks for approval.
/// </summary>
[Feature(OrderConstants.Features.Orders)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyOrdersAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyOrdersAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyOrdersAIToolsStartup(IStringLocalizer<MyOrdersAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyOrdersTool>(ListMyOrdersTool.TheName)
            .WithTitle(S["List My Orders"])
            .WithDescription(S["Lists the signed-in customer's own orders, newest first, with number, date, status, shipping status, total and whether money is still owed, and apart from them their quotes and the orders the store sent them to pay."])
            .WithCategory(S["My Orders"])
            .Selectable();

        services.AddCoreAITool<GetMyOrderTool>(GetMyOrderTool.TheName)
            .WithTitle(S["Get My Order"])
            .WithDescription(S["Shows one of the signed-in customer's own orders or quotes: lines, totals, status and shipping status, the quote, the invoice link, the pay link while it is unpaid, and what can still be returned with the return reasons and the returns already asked for."])
            .WithCategory(S["My Orders"])
            .Selectable();

        services.AddCoreAITool<DeclineMyQuoteTool>(DeclineMyQuoteTool.TheName)
            .WithTitle(S["Decline My Quote"])
            .WithDescription(S["Turns down one of the signed-in customer's own quotes that they asked for or the store sent, and that they are not paying. The quote is canceled for good."])
            .WithCategory(S["My Orders"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RequestQuoteTool>(RequestQuoteTool.TheName)
            .WithTitle(S["Request Quote"])
            .WithDescription(S["Turns the signed-in customer's cart into a quote request for the store to price, with a message and a purchase order number; the cart is emptied."])
            .WithCategory(S["My Orders"])
            .Selectable();
    }
}

/// <summary>
/// Registers the signed-in buyer's own return tools whenever the Returns and AI features are on. Each needs
/// <c>ViewOwnOrders</c>, as the account's Return items form does, and works only on the caller's own paid orders.
/// </summary>
[Feature(OrderConstants.Features.Returns)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyOrderReturnsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyOrderReturnsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyOrderReturnsAIToolsStartup(IStringLocalizer<MyOrderReturnsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<RequestMyOrderReturnTool>(RequestMyOrderReturnTool.TheName)
            .WithTitle(S["Request My Order Return"])
            .WithDescription(S["Asks the store to take back items of one of the signed-in customer's own paid orders: lines and quantities, a reason for each from the store's list, a refund or an exchange, and a comment. Asking refunds nothing."])
            .WithCategory(S["My Orders"])
            .Selectable();

        services.AddCoreAITool<WithdrawMyOrderReturnTool>(WithdrawMyOrderReturnTool.TheName)
            .WithTitle(S["Withdraw My Order Return"])
            .WithDescription(S["Takes back one of the signed-in customer's own return requests while the store hasn't answered it yet."])
            .WithCategory(S["My Orders"])
            .Selectable();
    }
}
