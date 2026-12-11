using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Checkout.AI;

/// <summary>
/// Lists the signed-in buyer's own saved cards as their account's payment methods page does
/// (<see cref="AccountPaymentMethods.ListAsync"/>): the cards kept for automatic payments, such as installments and
/// renewals, with the default first, and the cards saved with a provider at checkout. Each card is its brand, last four
/// digits, expiry and whether it is the default; no card number or provider reference is ever returned.
/// </summary>
internal sealed class ListMyPaymentMethodsTool : CheckoutAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyPaymentMethods";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists your saved cards: brand, last 4 digits, expiry, and which one is your default for automatic payments such as installments and renewals. A card's full number is never shown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var cards = await AccountPaymentMethods.ListAsync(
            services.GetService<ISavedPaymentMethodStore>(),
            services.GetServices<IWalletPaymentMethodSource>(),
            caller.FindFirstValue(ClaimTypes.NameIdentifier),
            services.GetRequiredService<IClock>().UtcNow,
            cancellationToken);
        var items = new List<object>();

        foreach (var card in cards)
        {
            items.Add(new
            {
                id = card.Id,
                kind = card.Kind,
                brand = card.Brand,
                last4 = card.Last4,
                expires = card.ExpirationMonth is { } month && card.ExpirationYear is { } year ? $"{month:00}/{year}" : null,
                expired = card.IsExpired,
                isDefault = card.IsDefault,
                lastCharged = await LocalTimeAsync(services, card.LastChargedUtc),
            });
        }

        return Json(new
        {
            items,
            count = items.Count,
            note = items.Count == 0
                ? "You have no saved cards."
                : "A kept card is charged for automatic payments such as installments and renewals; the default is charged when no other is named. A card saved at checkout can be paid with again. updateMyPaymentMethod makes a kept card the default or removes a card.",
        });
    }
}
