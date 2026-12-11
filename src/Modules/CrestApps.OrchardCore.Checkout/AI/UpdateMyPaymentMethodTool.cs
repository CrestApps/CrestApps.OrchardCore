using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Checkout.AI;

/// <summary>
/// Makes one of the signed-in buyer's own kept cards their default for automatic payments
/// (<see cref="ISavedPaymentMethodStore.SetDefaultAsync"/>), or removes one of their cards
/// (<see cref="AccountPaymentMethods.RemoveAsync"/>), as the buttons of their account's payment methods page do. A card
/// of someone else reads as not found. It always asks for approval, because it changes which card is charged.
/// </summary>
internal sealed class UpdateMyPaymentMethodTool : CheckoutAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateMyPaymentMethod";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The card's id, from listMyPaymentMethods."
        },
        "action": {
          "type": "string",
          "enum": ["makeDefault", "remove"],
          "description": "makeDefault makes a kept card the one charged for automatic payments; remove forgets the card."
        }
      },
      "required": ["id", "action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes one of your kept cards the default for automatic payments (action makeDefault), or removes one of your saved cards (action remove). A removed kept card is no longer charged for new automatic payments; a plan that copied it keeps charging it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var action = ReadString(arguments, "action");

        if (action is not ("makeDefault" or "remove"))
        {
            return "Nothing was changed: action must be makeDefault or remove.";
        }

        if (ReadString(arguments, "id") is not { } id)
        {
            return "Nothing was changed: give the card's id. Use listMyPaymentMethods to find it.";
        }

        var userId = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        var keptStore = services.GetService<ISavedPaymentMethodStore>();
        var notFound = $"Nothing was changed: you have no saved card with the id '{id}'. Use listMyPaymentMethods to find it.";

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        if (action == "makeDefault")
        {
            if (keptStore is null || await keptStore.FindAsync(userId, id, cancellationToken) is not { } kept)
            {
                return id.Contains(':', StringComparison.Ordinal)
                    ? "Nothing was changed: only a card kept for automatic payments can be the default. A card saved at checkout becomes one when a payment that keeps it, such as an installment plan's first, is made with it."
                    : notFound;
            }

            if (!await keptStore.SetDefaultAsync(userId, id, cancellationToken))
            {
                return notFound;
            }

            if (await CommitAsync(services, cancellationToken) is { } commitError)
            {
                return commitError;
            }

            return Json(new
            {
                id,
                card = kept.PaymentMethod?.Describe(),
                isDefault = true,
                message = "The card is now your default for automatic payments.",
            });
        }

        var removed = await AccountPaymentMethods.RemoveAsync(keptStore, services.GetServices<IWalletPaymentMethodSource>(), userId, id, cancellationToken);

        if (removed is null)
        {
            return notFound;
        }

        if (await CommitAsync(services, cancellationToken) is { } removeError)
        {
            return removeError;
        }

        return Json(new
        {
            id,
            removed = true,
            message = removed == AccountPaymentMethods.KeptKind
                ? "The card was removed. It is no longer charged for new automatic payments."
                : "The card was removed.",
        });
    }
}
