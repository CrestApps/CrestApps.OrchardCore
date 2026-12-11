using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.AI;

/// <summary>
/// Issues one new code of a coupon, such as for one customer, as the Generate codes form of Commerce › Coupons does for
/// one code (<see cref="CouponEditor.CheckCodeGeneration"/>, then <see cref="ICouponStore.GenerateCodesAsync"/>), and
/// returns that code and its discount link. It is the one exception to <c>generateCouponCodes</c> never returning codes:
/// the code is issued to be handed to someone, it can be used once unless told otherwise, and the tool always asks for
/// approval. The coupon's other codes are never returned.
/// </summary>
internal sealed class IssueCouponCodeTool : CouponAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "issueCouponCode";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "couponId": {
          "type": "string",
          "description": "The coupon's id, from listCoupons."
        },
        "code": {
          "type": "string",
          "description": "The coupon's own code, when the id is not known."
        },
        "prefix": {
          "type": "string",
          "description": "What the new code starts with: up to 12 letters, digits or dashes."
        },
        "uses": {
          "type": "integer",
          "description": "How many times the new code can be used: 1 by default."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Issues one new unique code of a coupon, with its discount and rules, to hand to one customer: it returns the code and the link that applies it at checkout. The code can be used once unless uses says otherwise. Not available for an automatic discount.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (coupon, error) = await FindCouponAsync(services, ReadString(arguments, "couponId"), ReadString(arguments, "code"), cancellationToken);

        if (coupon is null)
        {
            return error.Replace("Nothing was done", "Nothing was issued", StringComparison.Ordinal);
        }

        if (!TryReadInt(arguments, "uses", out var uses))
        {
            return "Nothing was issued: uses must be a whole number.";
        }

        uses ??= 1;

        var prefix = ReadString(arguments, "prefix")?.ToUpperInvariant();

        switch (CouponEditor.CheckCodeGeneration(coupon, 1, prefix, uses))
        {
            case CouponCodeGenerationProblem.Automatic:
                return "Nothing was issued: an automatic discount has no codes.";
            case CouponCodeGenerationProblem.Prefix:
                return $"Nothing was issued: a prefix is up to {CheckoutConstants.MaxCouponCodePrefixLength} letters, digits or dashes.";
            case CouponCodeGenerationProblem.UsesPerCode:
                return "Nothing was issued: uses must be greater than zero.";
            case CouponCodeGenerationProblem.Count:
                return "Nothing was issued: the code could not be generated.";
        }

        // A coupon that starts later can have codes issued ahead; one that is off, over or used up can't.
        var utcNow = services.GetRequiredService<IClock>().UtcNow;

        if (!coupon.IsRedeemable(utcNow) && !(coupon.IsEnabled && coupon.StartsUtc > utcNow))
        {
            return $"Nothing was issued: coupon {coupon.Code} can't be used (it is disabled, ended or used up). Change it with saveCoupon first.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        var codes = await services.GetRequiredService<ICouponStore>().GenerateCodesAsync(coupon, 1, prefix, uses, cancellationToken);

        if (await CommitAsync(services, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        if (codes.Count == 0)
        {
            return "Nothing was issued: the code could not be generated.";
        }

        var issued = codes[0].Code;

        return Json(new
        {
            couponId = coupon.ItemId,
            coupon = coupon.Code,
            code = issued,
            uses,
            discountLink = StoreDiscountLinks.Build(services, issued),
            message = $"Issued the code {issued} of {coupon.Code}; it can be used {(uses == 1 ? "once" : $"{uses} times")}, within the coupon's own dates and limits. Give it only to the person it is for.",
        });
    }
}
