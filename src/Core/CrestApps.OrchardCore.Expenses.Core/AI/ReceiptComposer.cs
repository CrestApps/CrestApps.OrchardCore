using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;

namespace CrestApps.OrchardCore.Expenses.Core.AI;

/// <summary>
/// Reads the fields of an expense from a receipt's text: merchant, date, total, tax and whether it is a refund. What
/// the model answers is checked here: a date must be a real day, an amount a number, a currency three letters, and a
/// card number is never kept. Nothing is saved until the person confirms the expense.
/// </summary>
public static class ReceiptComposer
{
    /// <summary>The prompt template.</summary>
    public const string Template = "expenses-receipt-extraction";

    /// <summary>The longest receipt text read.</summary>
    public const int MaxTextLength = 8000;

    /// <summary>
    /// Writes the input of an extraction: the receipt's text, without card numbers.
    /// </summary>
    /// <param name="receiptText">The receipt's text.</param>
    /// <returns>The input.</returns>
    public static string Input(string receiptText)
    {
        var text = (receiptText ?? string.Empty).Trim();

        return AISuggestionGuards.ToInput(new { receipt = text.Length > MaxTextLength ? text[..MaxTextLength] : text });
    }

    /// <summary>
    /// Reads the expense's fields.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="unreadable">The error when no total could be read.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading Read(string answer, string unreadable)
    {
        if (AISuggestionGuards.ReadJsonObject(answer) is not { } value || Money(value["total"]) is not { } total)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        var merchant = AISuggestionGuards.String(value, "merchant");
        merchant = merchant is null ? null : merchant.Length > 200 ? merchant[..200] : merchant;

        var date = DateOnly.TryParseExact(AISuggestionGuards.String(value, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;
        var tax = Money(value["tax"]);
        var refund = string.Equals(AISuggestionGuards.String(value, "documentType"), "Refund", StringComparison.OrdinalIgnoreCase) || total.Amount < 0;

        return new AISuggestionReading
        {
            Text = string.Join(" · ", new[] { merchant, date, $"{total.Text} {total.Currency}", tax is null ? null : $"tax {tax.Text} {tax.Currency}", refund ? "refund" : null }.Where(part => !string.IsNullOrEmpty(part))),
            Result = new JsonObject
            {
                ["merchant"] = merchant,
                ["date"] = date,
                ["total"] = total.ToJson(),
                ["tax"] = tax?.ToJson(),
                ["documentType"] = refund ? "Refund" : "Receipt",
                ["confirmedByUser"] = false,
            },
        };
    }

    private static ReadMoney Money(JsonNode node)
    {
        if (node is not JsonObject money)
        {
            return null;
        }

        var text = AISuggestionGuards.String(money, "amount") ?? (money["amount"] is JsonValue number && number.TryGetValue<decimal>(out var amount) ? amount.ToString(CultureInfo.InvariantCulture) : null);
        var currency = AISuggestionGuards.String(money, "currency")?.Trim().ToUpperInvariant();

        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            || currency is not { Length: 3 }
            || !currency.All(char.IsAsciiLetterUpper))
        {
            return null;
        }

        return new ReadMoney(parsed, text.Trim(), currency);
    }

    private sealed record ReadMoney(decimal Amount, string Text, string Currency)
    {
        public JsonObject ToJson()
            => new() { ["amount"] = Text, ["currency"] = Currency };
    }
}
