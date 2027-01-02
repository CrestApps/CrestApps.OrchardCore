using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders;

/// <summary>
/// Adds the Orders Agent and the Payments Agent while the Orders and AI features are on. The tools for returns, gift
/// cards, shipments, downloads, register shifts, fundraising, payments, store credit, loyalty points and Stripe join
/// when their features are on.
/// </summary>
[Feature(OrderConstants.Features.Orders)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent for orders, returns, downloads and register shifts.
    /// </summary>
    public const string OrdersAgentName = "orders-agent";

    /// <summary>
    /// The name of the agent for refunds, payment issues, store credit, loyalty points, gift cards and Stripe.
    /// </summary>
    public const string PaymentsAgentName = "payments-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(OrdersAgentName, agent =>
        {
            agent.DisplayText = S["Orders agent"];
            agent.Description = S["Works with the store's orders: finds and reads orders, explains why one is stuck, unpaid or not shipped, creates and changes draft orders and quotes and emails their invoices, cancels orders, resends order confirmations, and shows what an order still has to ship. It also makes returns for buyers, approves, declines and receives them, resets or revokes buyers' download links, reads register shifts and declares their tips, and reports a fundraising campaign's progress. Hand it any job about orders, draft orders, quotes, returns, download links, register shifts or a campaign's donations. Pass the order numbers or ids, the customer's email, the products and quantities, and any dates, messages or reasons the user gave."];
            agent.Instructions = """
                You work with the store's orders, returns, download links and register shifts.
                - Find the order with listOrders and read it with getOrder before you change, cancel or resend anything. Use diagnoseOrder when the job asks why an order is stuck, unpaid or not shipped.
                - saveDraftOrder can price the lines without saving; do that when the job only asks what a draft order or quote would cost. sendOrderInvoice then emails the buyer the link to review and pay it.
                - cancelOrder never refunds and can't be undone; say in your report that what was paid is still refundable.
                - Somebody without a receipt or an order number is still found: give listOrders words of their name and of what they bought, and the days it can have been. When several orders fit, ask which one it is. createOrderReturn then makes the return.
                - Read the return with getOrderReturn before you approve or decline it with updateOrderReturnStatus or record its items with receiveOrderReturn. Neither refunds.
                - When a buyer's download link doesn't work, list the order's entitlements with listOrderDownloads, then reset or revoke one with setOrderDownloadAccess.
                - Read the closed shift with listRegisterShifts before you declare or correct its tips with declareShiftTips.
                """;

            agent.AddTools(
                ListOrdersTool.TheName,
                GetOrderTool.TheName,
                DiagnoseOrderTool.TheName,
                SaveDraftOrderTool.TheName,
                ProductConstants.ListProductsToolName,
                CancelOrderTool.TheName,
                ResendOrderConfirmationTool.TheName,
                SendOrderInvoiceTool.TheName,
                ListOrderReturnsTool.TheName,
                GetOrderReturnTool.TheName,
                CreateOrderReturnTool.TheName,
                UpdateOrderReturnStatusTool.TheName,
                ReceiveOrderReturnTool.TheName,
                "getOrderFulfillment",
                "listOrderDownloads",
                "setOrderDownloadAccess",
                "listRegisterShifts",
                "declareShiftTips",
                "getFundraisingCampaignProgress");
        });

        services.AddAIAgent(PaymentsAgentName, agent =>
        {
            agent.DisplayText = S["Payments agent"];
            agent.Description = S["Works with the store's payments and refunds: previews and makes order refunds, refunds other payments such as subscription or booking payments, lists payment attempts, refunds and failed payment operations and settles them, adjusts customers' store credit and loyalty points, issues, changes, tops up and emails gift cards, and checks or disconnects the Stripe account. Hand it any job about refunds, payment attempts, refunds waiting to be settled by hand, payment issues, store credit, loyalty points, gift cards or Stripe. Pass the order number or ID, the customer's ID, the amount and currency, the gift card, and the reason the user gave."];
            agent.Instructions = """
                You work with the store's payments, refunds, store credit, loyalty points, gift cards and Stripe.
                - To refund an order, find it with listOrders (it takes an order number, the customer's name or email, or what they bought) and read it with getOrder, call previewRefund with the amount, currency and options, then call refundOrder with the previewToken it returns, the same values and a new idempotency key. A refund can't be undone.
                - The money for a returned item is refunded with the return's number as returnId; getOrder lists the order's returns. When an order or its return was refunded already, refund nothing: say when and how much.
                - Several customers can have the same name. Take the order of the one in the city or with the product the job names, never another one's because it can still be refunded.
                - refundPayment is only for a payment that is not an order's, such as a subscription or booking payment; find it with listPayments.
                - Settle a refund with resolveRefund only when the job says the customer was actually paid back outside the site, and give its reference. resolvePaymentIssue only closes an issue from listPaymentIssues; it moves no money.
                - Read the gift card with listGiftCards or getGiftCard before you change it. updateGiftCard never changes the balance; adjustGiftCardBalance does, with a reason and a new idempotency key. A card's full code is never shown.
                - adjustCustomerStoreCredit and adjustCustomerLoyaltyPoints need the customer's id, a reason and a new idempotency key; a positive store credit amount is money the store gives away.
                - Check Stripe with getStripeConnectionStatus before disconnectStripe; after a disconnect, checkout takes no card payments in that environment until someone connects again.
                """;

            agent.AddTools(
                ListOrdersTool.TheName,
                GetOrderTool.TheName,
                PreviewRefundTool.TheName,
                RefundOrderTool.TheName,
                "listPayments",
                "refundPayment",
                "listRefunds",
                "resolveRefund",
                "listPaymentIssues",
                "resolvePaymentIssue",
                "adjustCustomerStoreCredit",
                "adjustCustomerLoyaltyPoints",
                ListGiftCardsTool.TheName,
                GetGiftCardTool.TheName,
                IssueGiftCardTool.TheName,
                UpdateGiftCardTool.TheName,
                AdjustGiftCardBalanceTool.TheName,
                EmailGiftCardTool.TheName,
                "getStripeConnectionStatus",
                "disconnectStripe");
        });
    }
}
