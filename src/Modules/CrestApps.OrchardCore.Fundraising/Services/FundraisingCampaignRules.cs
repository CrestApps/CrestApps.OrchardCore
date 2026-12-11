using System.Globalization;

namespace CrestApps.OrchardCore.Fundraising.Services;

/// <summary>
/// The campaign editor's rules for a fundraising campaign's goal, least gift and suggested amounts, and how it stores
/// them. The Fundraising campaign part's editor (<c>FundraisingCampaignPartDisplayDriver</c>) and
/// <c>saveFundraisingCampaignSettings</c> both use them.
/// </summary>
internal static class FundraisingCampaignRules
{
    /// <summary>
    /// The most suggested amounts a campaign offers.
    /// </summary>
    public const int MaxSuggestedAmounts = 6;

    /// <summary>
    /// The least a donor can give when the campaign sets zero.
    /// </summary>
    public const decimal DefaultMinimumAmount = 1m;

    /// <summary>
    /// Reads an amount as the editor does: empty is zero, otherwise a number in the invariant culture.
    /// </summary>
    /// <param name="value">The text typed in.</param>
    /// <param name="amount">The amount.</param>
    /// <returns><see langword="true"/> when the text is empty or a number.</returns>
    public static bool TryParseAmount(string value, out decimal amount)
    {
        amount = 0m;

        return string.IsNullOrWhiteSpace(value) || decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>
    /// Checks a goal: zero (no goal) or more.
    /// </summary>
    /// <param name="goal">The goal.</param>
    /// <returns><see langword="true"/> when it can be saved.</returns>
    public static bool IsValidGoal(decimal goal)
        => goal >= 0m;

    /// <summary>
    /// Checks the least a donor can give: zero (the default) or more.
    /// </summary>
    /// <param name="minimum">The least amount.</param>
    /// <returns><see langword="true"/> when it can be saved.</returns>
    public static bool IsValidMinimumAmount(decimal minimum)
        => minimum >= 0m;

    /// <summary>
    /// Checks a suggested amount: more than zero.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <returns><see langword="true"/> when it can be offered.</returns>
    public static bool IsValidSuggestedAmount(decimal amount)
        => amount > 0m;

    /// <summary>
    /// Reads the suggested amounts as the editor takes them: numbers separated by commas, semicolons or spaces, each
    /// more than zero.
    /// </summary>
    /// <param name="text">The text typed in.</param>
    /// <param name="amounts">The amounts read before the first one that is not valid.</param>
    /// <returns><see langword="true"/> when every amount is valid.</returns>
    public static bool TryParseSuggestedAmounts(string text, out List<decimal> amounts)
    {
        amounts = [];

        foreach (var entry in (text ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseAmount(entry, out var amount) || !IsValidSuggestedAmount(amount))
            {
                return false;
            }

            amounts.Add(amount);
        }

        return true;
    }

    /// <summary>
    /// Stores the least a donor can give as the editor does: zero is the default of one, and it is never below one cent.
    /// </summary>
    /// <param name="minimum">The least amount.</param>
    /// <returns>The amount to store.</returns>
    public static decimal NormalizeMinimumAmount(decimal minimum)
        => Math.Max(0.01m, minimum == 0m ? DefaultMinimumAmount : minimum);

    /// <summary>
    /// Stores the suggested amounts as the editor does: each once, smallest first, at most <see cref="MaxSuggestedAmounts"/>.
    /// </summary>
    /// <param name="amounts">The amounts.</param>
    /// <returns>The amounts to store.</returns>
    public static decimal[] NormalizeSuggestedAmounts(IEnumerable<decimal> amounts)
        => [.. (amounts ?? []).Distinct().Order().Take(MaxSuggestedAmounts)];
}
