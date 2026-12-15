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
/// cards, shipments, downloads, fundraising, payments, store credit, loyalty points and Stripe join when their features
/// are on.
/// </summary>
[Feature(OrderConstants.Features.Orders)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent for orders, sales totals, returns, downloads and fundraising campaigns.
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
            agent.DisplayText = S["Orders Agent"];
            agent.Description = S["Works with the store's orders: finds and reads orders, explains why one is stuck, unpaid or not shipped, creates and changes draft orders and quotes and emails their invoices, cancels orders, resends order confirmations, emails a buyer who left a checkout unpaid its recovery email, and shows what an order still has to ship. It also sums the sales of a period, approves, declines and receives return requests, resets or revokes buyers' download links, and reports and sets up fundraising campaigns. Hand it any job about orders, draft orders, quotes, abandoned checkouts, sales totals, returns, download links or a campaign's donations and settings. Pass the order numbers or ids, the customer's email, the products and quantities, the period, and any dates, messages or reasons the user gave."];
            agent.Instructions = """
                You work with the store's orders, returns, download links, sales totals and fundraising campaigns.
                - Find the order with listOrders and read it with getOrder before you change, cancel or resend anything. Use diagnoseOrder when the job asks why an order is stuck, unpaid or not shipped.
                - saveDraftOrder can price the lines without saving; do that when the job only asks what a draft order or quote would cost. sendOrderInvoice then emails the buyer the link to review and pay it.
                - cancelOrder never refunds and can't be undone; say in your report that what was paid is still refundable.
                - sendCheckoutRecoveryEmail emails a buyer who left a checkout unpaid, once per order; it refuses a paid order, one already reminded and a buyer who paid since.
                - getSalesSummary sums the orders paid in a period, per currency; never add amounts of different currencies together. Days are in the site's time zone.
                - Read the return with getOrderReturn before you approve or decline it with updateOrderReturnStatus or record its items with receiveOrderReturn. Neither refunds.
                - When a buyer's download link doesn't work, list the order's entitlements with listOrderDownloads, then reset or revoke one with setOrderDownloadAccess.
                - Report a campaign's progress with getFundraisingCampaignProgress; change its goal, end date, suggested amounts, least gift or tax receipts with saveFundraisingCampaignSettings, which saves a draft unless the job says to publish.
                - Register shifts and their tips belong to the point-of-sale agent.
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
                SendCheckoutRecoveryEmailTool.TheName,
                GetSalesSummaryTool.TheName,
                ListOrderReturnsTool.TheName,
                GetOrderReturnTool.TheName,
                UpdateOrderReturnStatusTool.TheName,
                ReceiveOrderReturnTool.TheName,
                "getOrderFulfillment",
                "listOrderDownloads",
                "setOrderDownloadAccess",
                "getFundraisingCampaignProgress",
                "saveFundraisingCampaignSettings");
        });

        services.AddAIAgent(PaymentsAgentName, agent =>
        {
            agent.DisplayText = S["Payments Agent"];
            agent.Description = S["Works with the store's payments and refunds: previews and makes order refunds, refunds other payments such as subscription or booking payments, lists payment attempts, refunds and failed payment operations and settles them, adjusts customers' store credit and loyalty points, issues, changes, tops up and emails gift cards, and checks or disconnects the Stripe account. Hand it any job about refunds, payment attempts, refunds waiting to be settled by hand, payment issues, store credit, loyalty points, gift cards or Stripe. Pass the order number or id, the customer's id, the amount and currency, the gift card, and the reason the user gave."];
            agent.Instructions = """
                You work with the store's payments, refunds, store credit, loyalty points, gift cards and Stripe.
                - To refund an order, find it with listOrders (it takes an order number or the customer's email) and read it with getOrder, call previewRefund with the amount, currency and options, then call refundOrder with the previewToken it returns, the same values and a new idempotency key. A refund can't be undone.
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
