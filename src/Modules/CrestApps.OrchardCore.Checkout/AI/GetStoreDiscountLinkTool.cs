using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Checkout.AI;

/// <summary>
/// For a shopper, signed in or not: gives the discount link of a code the shopper has, the link the storefront's
/// <c>discount/{code}</c> page opens to take the code off at their next checkout, after checking the code as that page
/// does (a code a buyer can type, that can be used now). The checks are limited per client address with the same limit
/// as entering a code at checkout, so the tool can't be used to guess codes, and a code that can't be used gets the
/// page's own answer. Nothing else about the coupon is returned.
/// </summary>
internal sealed class GetStoreDiscountLinkTool : CheckoutAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getStoreDiscountLink";

    /// <summary>
    /// The scope of the limit on code checks, shared with entering a code at checkout.
    /// </summary>
    public const string LimitScope = "coupon-code";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "code": {
          "type": "string",
          "description": "The discount code the shopper has."
        },
        "redirect": {
          "type": "string",
          "description": "The page of the store to open after the code is kept, such as /products; the home page when left out."
        }
      },
      "required": ["code"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a shopper, signed in or not: checks a discount code they have and returns the link that keeps it for their next checkout, so it is taken off without typing it, optionally opening a page of the store after.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override bool RequiresSignIn => false;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "code") is not { } code)
        {
            return "Nothing was found: give the discount code.";
        }

        var redirect = ReadString(arguments, "redirect");

        if (redirect is not null && (!redirect.StartsWith('/') || redirect.StartsWith("//", StringComparison.Ordinal) || redirect.Contains('\\', StringComparison.Ordinal)))
        {
            return "Nothing was found: redirect must be a page of this store, such as /products.";
        }

        var unavailable = $"The code {code} isn't available.";
        var clientAddress = services.GetService<IHttpContextAccessor>()?.HttpContext?.Connection.RemoteIpAddress?.ToString();

        if (!await services.GetRequiredService<IPaymentAttemptLimiter>().AcquireAsync(LimitScope, clientAddress ?? "unknown"))
        {
            return unavailable;
        }

        var coupon = await services.GetRequiredService<ICouponStore>().GetByCodeAsync(code, cancellationToken);

        if (coupon is not { CanBeTyped: true } || !coupon.IsRedeemable(services.GetRequiredService<IClock>().UtcNow))
        {
            return unavailable;
        }

        return Json(new
        {
            code = coupon.Code,
            description = coupon.Description,
            link = StoreDiscountLinks.Build(services, coupon.Code, redirect),
            message = $"Opening the link keeps the code {coupon.Code} for the next checkout for 7 days; it is taken off when the order qualifies.",
        });
    }
}
