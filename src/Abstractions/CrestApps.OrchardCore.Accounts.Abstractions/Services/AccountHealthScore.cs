using CrestApps.OrchardCore.Accounts.Models;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// The arithmetic of the health score.
/// </summary>
public static class AccountHealthScore
{
    /// <summary>
    /// Returns the weighted average of the signals present, rounded to a whole number, or <see langword="null"/> when no
    /// signal with a weight above 0 is present. A signal without a weight has
    /// <see cref="AccountHealthSettings.DefaultWeight"/>.
    /// </summary>
    /// <param name="signals">The signals present.</param>
    /// <param name="weights">The weights, by signal key.</param>
    public static int? Combine(IEnumerable<AccountHealthSignal> signals, IReadOnlyDictionary<string, int> weights)
    {
        ArgumentNullException.ThrowIfNull(signals);

        decimal total = 0;
        decimal weightSum = 0;

        foreach (var signal in signals)
        {
            var weight = weights is not null && signal.Key is not null && weights.TryGetValue(signal.Key, out var set)
                ? Math.Clamp(set, 0, AccountHealthSettings.MaxWeight)
                : AccountHealthSettings.DefaultWeight;

            if (weight == 0)
            {
                continue;
            }

            total += weight * Math.Clamp(signal.Score, 0, 100);
            weightSum += weight;
        }

        return weightSum == 0 ? null : (int)Math.Round(total / weightSum, MidpointRounding.AwayFromZero);
    }
}
