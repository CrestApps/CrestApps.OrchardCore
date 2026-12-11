using CrestApps.Core.AI;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders;

/// <summary>
/// Registers the sales summary and the checkout recovery email tools whenever the Orders and AI features are on. Both
/// need <c>ManageOrders</c>, as Commerce › Orders and the Sales report do; the recovery email asks for approval, because
/// it emails a buyer.
/// </summary>
[Feature(OrderConstants.Features.Orders)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SalesAndRecoveryAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SalesAndRecoveryAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SalesAndRecoveryAIToolsStartup(IStringLocalizer<SalesAndRecoveryAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetSalesSummaryTool>(GetSalesSummaryTool.TheName)
            .WithTitle(S["Get Sales Summary"])
            .WithDescription(S["Sums the orders paid in a period, in each currency: orders, items sold, gross sales, discounts, shipping, tax, total charged, refunded, net, average order value and items per order, optionally by day or month and for one channel. Days are in the site's time zone; amounts in different currencies are never added together."])
            .WithCategory(S["Orders"])
            .Selectable();

        services.AddCoreAITool<SendCheckoutRecoveryEmailTool>(SendCheckoutRecoveryEmailTool.TheName)
            .WithTitle(S["Send Checkout Recovery Email"])
            .WithDescription(S["Emails the buyer of an unpaid or left checkout its recovery email now: what they chose and a link back to finish paying. It is sent once per order, only for an order awaiting payment or canceled because the buyer left, and not when the buyer paid for an order since."])
            .WithCategory(S["Orders"])
            .AsExternal()
            .Selectable();
    }
}
