namespace CrestApps.OrchardCore.Orders.Core;

/// <summary>
/// Names shared by the Orders module.
/// </summary>
public static class OrderConstants
{
    /// <summary>
    /// The attempt policies Orders registers. Each can be overridden by name under
    /// <c>CrestApps_Throttling:AttemptPolicies</c>.
    /// </summary>
    public static class AttemptPolicies
    {
        /// <summary>
        /// Wrong gift card codes per network: 5 per 10 minutes, then blocked 30 minutes. From a network every visitor may
        /// share (<see cref="GiftCardCodeProxy"/>) it counts a signed-in shopper by their account and a guest by their checkout.
        /// </summary>
        public const string GiftCardCode = "gift-card-code";

        /// <summary>
        /// Wrong gift card codes from one loopback or private address, or from none, which can be a proxy's whose forwarded
        /// address no one applied, and so every visitor's: 50 per 30 minutes.
        /// </summary>
        public const string GiftCardCodeProxy = "gift-card-code-proxy";

        /// <summary>
        /// Order lookups per network: 10 per 10 minutes.
        /// </summary>
        public const string OrderLookupNetwork = "order-lookup-network";

        /// <summary>
        /// Order lookups per e-mail address: 5 per hour.
        /// </summary>
        public const string OrderLookupEmail = "order-lookup-email";

        /// <summary>
        /// Accounts created from an order, and passwords chosen for them, per network: 5 per hour. From a network every
        /// visitor may share (<see cref="OrderCreateAccountProxy"/>) it counts each e-mail address on an order and each new
        /// account by itself.
        /// </summary>
        public const string OrderCreateAccount = "order-create-account";

        /// <summary>
        /// Accounts created from an order, and passwords chosen for them, from one loopback or private address, or from none,
        /// which can be a proxy's whose forwarded address no one applied, and so every visitor's: 120 per hour.
        /// </summary>
        public const string OrderCreateAccountProxy = "order-create-account-proxy";
    }

    /// <summary>
    /// The display types an order is built in for the sections other modules add to its pages.
    /// </summary>
    public static class DisplayTypes
    {
        /// <summary>
        /// The order's admin page, also a customer's own order under My Orders.
        /// </summary>
        public const string DetailAdmin = "DetailAdmin";

        /// <summary>
        /// The page a guest opens from the order's link.
        /// </summary>
        public const string Detail = "Detail";
    }

    /// <summary>
    /// The YesSql collection orders are stored in.
    /// </summary>
    public const string CollectionName = "Orders";

    /// <summary>
    /// The record kind of an order: what a record reference to an order names. It is stored in every reference, so it
    /// never changes.
    /// </summary>
    public const string RecordKind = "Order";

    /// <summary>
    /// The key gift cards pay toward checkouts with (<see cref="Checkout.Services.ICheckoutTenderProvider.Key"/>).
    /// </summary>
    public const string GiftCardTenderKey = "gift-card";

    /// <summary>
    /// What the identifier of an order's refund starts with when it was given as store credit, so no payment was refunded.
    /// </summary>
    public const string StoreCreditRefundPrefix = "store-credit:";

    /// <summary>
    /// The product type the Gift Cards feature makes for selling gift cards.
    /// </summary>
    public const string GiftCardContentType = "GiftCard";

    /// <summary>
    /// The key of the concealed checkout step that carries an order's lines.
    /// </summary>
    public const string CheckoutStepKey = "Order";

    /// <summary>
    /// The site settings group of the Orders settings.
    /// </summary>
    public const string SettingsGroupId = "orders";

    public const string ReturnsSettingsGroupId = "returns";

    /// <summary>
    /// The notification type of the notice staff get when a paid order was sold over capacity.
    /// </summary>
    public const string OversoldNotificationType = "OrderOversold";

    /// <summary>
    /// The resumable upgrade step that indexes the unpaid orders again, with when each committed part of its account's
    /// budget.
    /// </summary>
    public const string UnpaidOrderBudgetsStepName = "Orders.UnpaidOrderBudgets";

    /// <summary>
    /// The rate-limit group of Find my order, which anyone can post to.
    /// </summary>
    public const string FindRateLimitGroup = "find-order";

    public static class Features
    {
        public const string Orders = "CrestApps.OrchardCore.Orders";

        public const string Returns = "CrestApps.OrchardCore.Orders.Returns";

        public const string GiftCards = "CrestApps.OrchardCore.Orders.GiftCards";

        /// <summary>
        /// The orders API under <c>api/commerce/v1</c>: checking out the cart, the buyer's orders and returns, and the
        /// store's order operations.
        /// </summary>
        public const string Api = "CrestApps.OrchardCore.Orders.Api";
    }

    public static class RouteNames
    {
        public const string MyOrders = "MyOrders";

        public const string MyOrder = "MyOrder";

        public const string View = "OrdersView";

        /// <summary>
        /// The page that pays an order a guest opened from its link.
        /// </summary>
        public const string Pay = "GuestOrderPay";

        public const string Find = "OrdersFind";
    }
}
