using CrestApps.OrchardCore.Api;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Checkout.Core.Api;

/// <summary>
/// Put on every API route that changes what a checkout costs (shipping, contact, codes, balances). Before the change, a
/// payment begun for the old total is canceled at the provider and superseded, so its client secret can't settle the old
/// amount; when the provider has already taken it, won't cancel it, or was turned off, the change is refused with 409. The
/// checkout's lock, the one a payment is begun under, is held from the release until the change is committed, so a payment
/// begun meanwhile waits for the new total instead of being made for the old one.
/// </summary>
public sealed class ReleaseLivePaymentEndpointFilter : IEndpointFilter
{
    /// <summary>
    /// The route value that names the checkout.
    /// </summary>
    public const string RouteValueName = "id";

    /// <inheritdoc/>
    public async ValueTask<object> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;

        if (!httpContext.Request.RouteValues.TryGetValue(RouteValueName, out var value) || value?.ToString() is not { Length: > 0 } sessionId)
        {
            return await next(context);
        }

        var services = httpContext.RequestServices;
        var sessions = services.GetRequiredService<ICheckoutSessionStore>();

        // Only a checkout the caller owns is touched: the lookup is the same ownership-checked one the handlers use, and
        // it runs before the lock is taken, so a stranger who knows a checkout id can neither cancel its payment nor keep
        // its lock busy. Anything else is left to the handler, which answers 404. The checkout is read again under the
        // lock, so what a payment begun just before left on it is what the edit sees.
        await using var edit = await services.GetRequiredService<ICheckoutPaymentReleaseService>()
            .BeginOwnedEditAsync(sessionId, cancellationToken => CheckoutApi.FindOpenAsync(sessions, sessionId, cancellationToken), httpContext.RequestAborted);

        if (edit is null)
        {
            return await next(context);
        }

        var released = edit.Result == CheckoutPaymentReleaseResult.Released
            ? await edit.ReleaseAsync(httpContext.RequestAborted)
            : edit.Result;

        if (released != CheckoutPaymentReleaseResult.Released)
        {
            return released == CheckoutPaymentReleaseResult.ProviderUnavailable
                ? ApiProblems.Conflict(
                    CommerceProblemCodes.PaymentMethodUnavailable,
                    "A payment for this checkout was started with a payment method that isn't available right now, so the checkout can't be changed. Try again later, or contact the store.")
                : ApiProblems.Conflict(
                    CommerceProblemCodes.PaymentInProgress,
                    "A payment for this checkout is in progress. Wait for it to finish before changing the checkout.");
        }

        // Saved before the change is made, so a change that fails keeps the payment set aside. The handler reads the checkout
        // itself, after this.
        await edit.SaveReleaseAsync(httpContext.RequestAborted);

        var result = await next(context);

        // Committed before the lock is let go, so the next payment begun reads the new total.
        await edit.CommitAsync(httpContext.RequestAborted);

        return result;
    }
}
