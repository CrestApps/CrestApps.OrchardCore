using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Says what a gift card is issued for, or how its balance changes, before a person approves it.
/// </summary>
internal sealed class GiftCardCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GiftCardCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GiftCardCallDescriber(
        IStringLocalizer<GiftCardCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        if (toolName == EmailGiftCardTool.TheName)
        {
            return await DescribeEmailAsync(arguments, cancellationToken);
        }

        if (!AIModuleTools.TryReadDecimal(arguments, "amount", out var read) || read is not { } amount || amount == 0m)
        {
            return null;
        }

        if (toolName == IssueGiftCardTool.TheName)
        {
            return DescribeIssue(arguments, amount);
        }

        var (card, _) = await GiftCardAIToolBase.FindCardAsync(arguments.Services, AIModuleTools.ReadString(arguments, "giftCardId"), cancellationToken);

        if (card is null)
        {
            return S["This will be refused: the gift card was not found."];
        }

        if (!string.Equals(AIModuleTools.ReadString(arguments, "currency"), card.Currency, StringComparison.OrdinalIgnoreCase) || card.Balance + amount < 0m)
        {
            return S["This will be refused: the gift card that ends in {0} holds {1}, and the amount given does not fit that.", card.LastCharacters, AIToolCallText.Money(card.Balance, card.Currency)];
        }

        var after = AIToolCallText.Money(card.Balance + amount, card.Currency);

        return amount > 0m
            ? S["Add {0} to the gift card that ends in {1}. It then holds {2}.", AIToolCallText.Money(amount, card.Currency), card.LastCharacters, after]
            : S["Take {0} off the gift card that ends in {1}. It then holds {2}.", AIToolCallText.Money(-amount, card.Currency), card.LastCharacters, after];
    }

    private async Task<string> DescribeEmailAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (card, _) = await GiftCardAIToolBase.FindCardAsync(arguments.Services, AIModuleTools.ReadString(arguments, "giftCardId"), cancellationToken);

        return card is null
            ? S["This will be refused: the gift card was not found."]
            : string.IsNullOrWhiteSpace(card.RecipientEmail)
                ? S["This will be refused: the gift card that ends in {0} has no e-mail address to send it to.", card.LastCharacters]
                : S["E-mail the code of the gift card that ends in {0}, which holds {1}, to {2}. Whoever has the code can pay with it.", card.LastCharacters, AIToolCallText.Money(card.Balance, card.Currency), card.RecipientEmail];
    }

    private string DescribeIssue(AIFunctionArguments arguments, decimal amount)
    {
        if (amount < 0m || AIModuleTools.ReadString(arguments, "currency")?.ToUpperInvariant() is not { Length: 3 } currency ||
            !AIModuleTools.TryReadBool(arguments, "sendEmail", out var sendEmail))
        {
            return null;
        }

        var value = AIToolCallText.Money(amount, currency);

        return sendEmail == true && AIModuleTools.ReadString(arguments, "recipientEmail") is { } email
            ? S["Issue a gift card of {0} and e-mail its code to {1}. Whoever has the code can pay with it.", value, email]
            : S["Issue a gift card of {0}. Its code is not e-mailed.", value];
    }
}
