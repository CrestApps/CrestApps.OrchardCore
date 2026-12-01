using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Admin;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// RL-3: every endpoint of a money module that a guest, a customer or another site can call carries a request group of
/// Orchard Core's Rate Limits (<see cref="IRateLimitGroupMetadata"/>), so the store can limit it under
/// <b>Tools &gt; Rate Limits</b> and the module's built-in limit applies. Read from the tenant's endpoint data source with
/// every feature of the money modules enabled, so a route is checked with the metadata the request pipeline sees, however
/// it was mapped. The allowlist of untagged endpoints may only shrink.
/// </summary>
/// <remarks>
/// An endpoint is checked when its module has a feature in <see cref="CommerceEndpointsFixture.MoneyCategories"/>, it is
/// not an admin route, and it is a minimal API (any verb), an MVC action that changes something (any verb but GET and
/// HEAD), or one of the MVC pages listed in <see cref="_secretCheckingPages"/> that check a secret on GET.
/// </remarks>
[Collection(CommerceEndpointsCollection.Name)]
public sealed class EndpointRateLimitGroupTests
{
    // Endpoints that carry no group yet, as "Module: VERBS /pattern". Tag one and remove it here; the test fails while a
    // listed endpoint carries a group or is gone. Never add one.
    private static readonly HashSet<string> _untagged = new(StringComparer.Ordinal)
    {
        "CrestApps.OrchardCore.Accounts.B2B: GET /api/commerce/v1/account/business",
        "CrestApps.OrchardCore.Accounts.B2B: GET /api/commerce/v1/account/business/approvals",
        "CrestApps.OrchardCore.Accounts.B2B: POST /account/business/approvals/{orderId}",
        "CrestApps.OrchardCore.Accounts.B2B: POST /api/commerce/v1/account/business/approvals/{orderId}",
        "CrestApps.OrchardCore.Accounts.B2B: POST /punchout/oci/{accountId}",
        "CrestApps.OrchardCore.AgenticCommerce: GET /.well-known/oauth-authorization-server",
        "CrestApps.OrchardCore.AgenticCommerce: POST /agentic-commerce/continue/{token}",
        "CrestApps.OrchardCore.AgenticCommerce: POST /agentic-commerce/embedded/{token}/auth",
        "CrestApps.OrchardCore.Bookings: POST /bookings/request",
        "CrestApps.OrchardCore.Carts: POST /api/commerce/v1/cart/merge",
        "CrestApps.OrchardCore.Carts: POST /wishlist/{contentItemId}/add",
        "CrestApps.OrchardCore.Carts: POST /wishlist/{contentItemId}/remove",
        "CrestApps.OrchardCore.Checkout: DELETE /api/commerce/v1/coupons/{couponId}",
        "CrestApps.OrchardCore.Checkout: GET /api/commerce/v1/coupons",
        "CrestApps.OrchardCore.Checkout: GET /api/commerce/v1/coupons/{couponId}",
        "CrestApps.OrchardCore.Checkout: POST /api/commerce/v1/coupons",
        "CrestApps.OrchardCore.Checkout: PUT /api/commerce/v1/coupons/{couponId}",
        "CrestApps.OrchardCore.Classifieds: POST /account/listings/{contentItemId}/renew",
        "CrestApps.OrchardCore.Classifieds: POST /account/listings/{contentItemId}/upgrade/{productId}",
        "CrestApps.OrchardCore.Classifieds: POST /listings/edit/{contentItemId}",
        "CrestApps.OrchardCore.Classifieds: POST /listings/post/{contentType}",
        "CrestApps.OrchardCore.Customers: DELETE /api/commerce/v1/me/addresses/{addressId}",
        "CrestApps.OrchardCore.Customers: GET /api/commerce/v1/customers",
        "CrestApps.OrchardCore.Customers: GET /api/commerce/v1/customers/{customerId}",
        "CrestApps.OrchardCore.Customers: GET /api/commerce/v1/me",
        "CrestApps.OrchardCore.Customers: POST /account/addresses/add",
        "CrestApps.OrchardCore.Customers: POST /account/addresses/{addressId}",
        "CrestApps.OrchardCore.Customers: POST /account/addresses/{addressId}/delete",
        "CrestApps.OrchardCore.Customers: POST /account/details",
        "CrestApps.OrchardCore.Customers: POST /api/commerce/v1/me/addresses",
        "CrestApps.OrchardCore.Customers: PUT /api/commerce/v1/me",
        "CrestApps.OrchardCore.Customers: PUT /api/commerce/v1/me/addresses/{addressId}",
        "CrestApps.OrchardCore.Inventory: GET /api/commerce/v1/inventory",
        "CrestApps.OrchardCore.Inventory: GET /api/commerce/v1/inventory/{stockItemId}",
        "CrestApps.OrchardCore.Inventory: GET /api/commerce/v1/products/{id}/availability",
        "CrestApps.OrchardCore.Inventory: POST /api/commerce/v1/inventory/{stockItemId}/adjust",
        "CrestApps.OrchardCore.Inventory: POST /api/commerce/v1/inventory/{stockItemId}/receive",
        "CrestApps.OrchardCore.Inventory: POST /api/commerce/v1/inventory/{stockItemId}/transfer",
        "CrestApps.OrchardCore.Inventory: POST /stock/alerts",
        "CrestApps.OrchardCore.Inventory: PUT /api/commerce/v1/inventory/{stockItemId}/count",
        "CrestApps.OrchardCore.Invoicing: ANY /CrestApps.OrchardCore.Invoicing/Estimate/Pdf/{id?}",
        "CrestApps.OrchardCore.Invoicing: ANY /CrestApps.OrchardCore.Invoicing/Estimate/Show/{id?}",
        "CrestApps.OrchardCore.Invoicing: ANY /CrestApps.OrchardCore.Invoicing/Invoice/Pdf/{id?}",
        "CrestApps.OrchardCore.Invoicing: ANY /CrestApps.OrchardCore.Invoicing/Invoice/Show/{id?}",
        "CrestApps.OrchardCore.Invoicing: ANY /estimates/view/{token}",
        "CrestApps.OrchardCore.Invoicing: ANY /estimates/view/{token}/pdf",
        "CrestApps.OrchardCore.Invoicing: ANY /invoices/view/{token}",
        "CrestApps.OrchardCore.Invoicing: ANY /invoices/view/{token}/pdf",
        "CrestApps.OrchardCore.Invoicing: GET /api/commerce/v1/invoices",
        "CrestApps.OrchardCore.Invoicing: GET /api/commerce/v1/invoices/by-number/{number}",
        "CrestApps.OrchardCore.Invoicing: GET /api/commerce/v1/invoices/{invoiceId}",
        "CrestApps.OrchardCore.Invoicing: GET /api/commerce/v1/invoices/{invoiceId}/pdf",
        "CrestApps.OrchardCore.Invoicing: GET /api/commerce/v1/me/invoices",
        "CrestApps.OrchardCore.Invoicing: GET /api/commerce/v1/me/invoices/{invoiceId}",
        "CrestApps.OrchardCore.Invoicing: POST /CrestApps.OrchardCore.Invoicing/Estimate/Accept/{id?}",
        "CrestApps.OrchardCore.Invoicing: POST /CrestApps.OrchardCore.Invoicing/Estimate/Decline/{id?}",
        "CrestApps.OrchardCore.Invoicing: POST /api/commerce/v1/invoices",
        "CrestApps.OrchardCore.Invoicing: POST /api/commerce/v1/invoices/{invoiceId}/issue",
        "CrestApps.OrchardCore.Invoicing: POST /api/commerce/v1/invoices/{invoiceId}/payments",
        "CrestApps.OrchardCore.Invoicing: POST /api/commerce/v1/invoices/{invoiceId}/send",
        "CrestApps.OrchardCore.Invoicing: POST /api/commerce/v1/invoices/{invoiceId}/void",
        "CrestApps.OrchardCore.Invoicing: POST /api/commerce/v1/usage",
        "CrestApps.OrchardCore.Invoicing: POST /estimates/view/{token}/accept",
        "CrestApps.OrchardCore.Invoicing: POST /estimates/view/{token}/decline",
        "CrestApps.OrchardCore.Invoicing: POST /my-invoices/pay",
        "CrestApps.OrchardCore.Marketing: POST /marketing/unsubscribe",
        "CrestApps.OrchardCore.Marketplace: POST /account/vendor/payouts",
        "CrestApps.OrchardCore.Markets: POST /market",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/me/orders",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/me/orders/{orderId}",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/me/orders/{orderId}/returnable",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/me/orders/{orderId}/returns",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/orders",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/orders/by-number/{number}",
        "CrestApps.OrchardCore.Orders: GET /api/commerce/v1/orders/{orderId}",
        "CrestApps.OrchardCore.Orders: GET /orders/view/{token}",
        "CrestApps.OrchardCore.Orders: GET /orders/view/{token}/invoice",
        "CrestApps.OrchardCore.Orders: POST /account/orders/{orderId}/decline-quote",
        "CrestApps.OrchardCore.Orders: POST /account/orders/{orderId}/return",
        "CrestApps.OrchardCore.Orders: POST /account/orders/{orderId}/returns/{returnId}/withdraw",
        "CrestApps.OrchardCore.Orders: POST /api/commerce/v1/me/orders/{orderId}/decline-quote",
        "CrestApps.OrchardCore.Orders: POST /api/commerce/v1/me/orders/{orderId}/returns",
        "CrestApps.OrchardCore.Orders: POST /api/commerce/v1/me/orders/{orderId}/returns/{returnId}/withdraw",
        "CrestApps.OrchardCore.Orders: POST /api/commerce/v1/me/quotes",
        "CrestApps.OrchardCore.Orders: POST /api/commerce/v1/orders/{orderId}/cancel",
        "CrestApps.OrchardCore.Orders: POST /api/commerce/v1/orders/{orderId}/refunds",
        "CrestApps.OrchardCore.Orders: POST /cart/quote",
        "CrestApps.OrchardCore.Orders: POST /orders/view/{token}/return",
        "CrestApps.OrchardCore.Orders: POST /orders/view/{token}/returns/{returnId}/withdraw",
        "CrestApps.OrchardCore.PointOfSale: GET /api/commerce/v1/pos/registers",
        "CrestApps.OrchardCore.PointOfSale: GET /api/commerce/v1/pos/registers/{registerId}/keys",
        "CrestApps.OrchardCore.PointOfSale: GET /api/commerce/v1/pos/sales/{orderId}/receipt",
        "CrestApps.OrchardCore.PointOfSale: GET /api/commerce/v1/pos/shifts/{shiftId}",
        "CrestApps.OrchardCore.PointOfSale: POST /api/commerce/v1/pos/registers/{registerId}/shifts",
        "CrestApps.OrchardCore.PointOfSale: POST /api/commerce/v1/pos/sales",
        "CrestApps.OrchardCore.PointOfSale: POST /api/commerce/v1/pos/sales/{orderId}/receipt/email",
        "CrestApps.OrchardCore.PointOfSale: POST /api/commerce/v1/pos/shifts/{shiftId}/cash",
        "CrestApps.OrchardCore.PointOfSale: POST /api/commerce/v1/pos/shifts/{shiftId}/close",
        "CrestApps.OrchardCore.Products: GET /api/commerce/v1/products",
        "CrestApps.OrchardCore.Products: GET /api/commerce/v1/products/{id}",
        "CrestApps.OrchardCore.Reviews: POST /reviews/{productId}",
        "CrestApps.OrchardCore.Shipping: GET /api/commerce/v1/me/orders/{orderId}/shipments",
        "CrestApps.OrchardCore.Shipping: GET /api/commerce/v1/orders/{orderId}/shipments",
        "CrestApps.OrchardCore.Shipping: POST /api/commerce/v1/orders/{orderId}/shipments",
        "CrestApps.OrchardCore.Shipping: POST /api/commerce/v1/shipments/{shipmentId}/deliver",
        "CrestApps.OrchardCore.Shipping: POST /api/commerce/v1/shipments/{shipmentId}/ship",
        "CrestApps.OrchardCore.Stripe: GET /api/commerce/v1/pos/terminal/readers",
        "CrestApps.OrchardCore.Stripe: POST /account/payment-methods/kept/{id}/default",
        "CrestApps.OrchardCore.Stripe: POST /account/payment-methods/kept/{id}/remove",
        "CrestApps.OrchardCore.Stripe: POST /account/payment-methods/{paymentMethodId}/remove",
        "CrestApps.OrchardCore.Stripe: POST /api/commerce/v1/pos/terminal/readers",
        "CrestApps.OrchardCore.Stripe: POST /api/commerce/v1/pos/terminal/readers/{readerId}/test-card",
        "CrestApps.OrchardCore.Subscriptions: POST /account/subscriptions/{itemId}/cancel",
    };

    // MVC pages a GET of which checks a secret (a token or a code in the address) or shows a checkout, by Controller.Action.
    private static readonly string[] _secretCheckingPages =
    [
        "Checkout.Display",
        "DiscountLink.Apply",
        "Downloads.Index",
        "OrderView.Index",
        "OrderView.Invoice",
    ];

    private readonly CommerceEndpointsFixture _fixture;

    public EndpointRateLimitGroupTests(CommerceEndpointsFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void EveryMoneyEndpoint_HasARateLimitGroup()
    {
        var unexpected = Scan()
            .Where(endpoint => !endpoint.HasGroup && !_untagged.Contains(endpoint.Key))
            .Select(endpoint => endpoint.Key)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(unexpected.Count == 0, BuildMessage(
            "These endpoints of a money module can be called by a guest, a customer or another site and carry no rate limit " +
            "group. Tag each with .WithRateLimitGroup(...) or [RateLimitGroup(...)] and register the group's built-in limit " +
            "in a startup that requires the Rate Limits feature:",
            unexpected));
    }

    [Fact]
    public void TheAllowlist_OnlyShrinks()
    {
        var untagged = Scan().Where(endpoint => !endpoint.HasGroup).Select(endpoint => endpoint.Key).ToHashSet(StringComparer.Ordinal);
        var stale = _untagged.Where(entry => !untagged.Contains(entry)).Order(StringComparer.Ordinal).ToList();

        Assert.True(stale.Count == 0, BuildMessage("These allowlisted endpoints now carry a group, or are gone; remove them from the allowlist:", stale));
    }

    [Fact]
    public void TheScan_ReadsTheMoneyModulesEndpoints()
    {
        var endpoints = Scan().ToList();

        // Every feature of a money module enabled, and their routes read through the tenant's own data source.
        Assert.Contains("OrchardCore.RateLimits", _fixture.EnabledFeatures);
        Assert.Contains("CrestApps.OrchardCore.Checkout", _fixture.MoneyModules);
        Assert.Contains("CrestApps.OrchardCore.Stripe", _fixture.MoneyModules);

        // A tagged minimal API, a tagged MVC action, and the secret-checking pages are all seen.
        Assert.Contains(endpoints, endpoint => endpoint.Key.EndsWith("/checkout/{sessionId}/payment/begin", StringComparison.Ordinal) && endpoint.HasGroup);
        Assert.Contains(endpoints, endpoint => endpoint.Key.Contains("stripe/webhook", StringComparison.OrdinalIgnoreCase) && endpoint.HasGroup);
        Assert.Contains(endpoints, endpoint => endpoint.IsMvc && endpoint.HasGroup);

        foreach (var page in _secretCheckingPages)
        {
            Assert.True(endpoints.Any(endpoint => endpoint.Action == page), $"The page '{page}' is no longer found; update the list.");
        }

        // An admin route is never in scope, and no money module is left out because its endpoints went unread.
        Assert.DoesNotContain(endpoints, endpoint => endpoint.Key.Contains(" /Admin/", StringComparison.OrdinalIgnoreCase));
        Assert.True(endpoints.Count > 50, $"Only {endpoints.Count} money endpoints were read; the scan no longer sees the tenant's routes.");
    }

    private IEnumerable<ScannedEndpoint> Scan()
    {
        foreach (var endpoint in _fixture.Endpoints.OfType<RouteEndpoint>())
        {
            var metadata = endpoint.Metadata;
            var action = metadata.GetMetadata<ControllerActionDescriptor>();
            var assembly = action?.ControllerTypeInfo.Assembly
                ?? metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Assembly
                ?? endpoint.RequestDelegate?.Method.DeclaringType?.Assembly;

            var module = assembly?.GetName().Name;

            if (module is null || !_fixture.MoneyModules.Contains(module) || IsAdmin(endpoint))
            {
                continue;
            }

            var verbs = metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
            var actionName = action is null ? null : $"{action.ControllerName}.{action.ActionName}";

            var inScope = action is null ||
                verbs.Count == 0 ||
                verbs.Any(verb => !HttpMethods.IsGet(verb) && !HttpMethods.IsHead(verb)) ||
                _secretCheckingPages.Contains(actionName, StringComparer.Ordinal);

            if (!inScope)
            {
                continue;
            }

            var hasGroup = metadata.GetOrderedMetadata<IRateLimitGroupMetadata>().Any(group => group.GroupNames?.Count > 0);
            var verbText = verbs.Count == 0 ? "ANY" : string.Join(',', verbs.Order(StringComparer.Ordinal));

            yield return new ScannedEndpoint(
                $"{module}: {verbText} /{endpoint.RoutePattern.RawText?.TrimStart('/')}",
                hasGroup,
                action is not null,
                actionName);
        }
    }

    private static bool IsAdmin(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<AdminAttribute>() is not null)
        {
            return true;
        }

        var pattern = endpoint.RoutePattern.RawText?.TrimStart('/') ?? string.Empty;

        return pattern.StartsWith("Admin/", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(pattern, "Admin", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildMessage(string header, IEnumerable<string> lines)
    {
        var message = new StringBuilder().AppendLine(header);

        foreach (var line in lines)
        {
            message.Append("    ").AppendLine(line);
        }

        return message.ToString();
    }

    private sealed record ScannedEndpoint(string Key, bool HasGroup, bool IsMvc, string Action);
}
