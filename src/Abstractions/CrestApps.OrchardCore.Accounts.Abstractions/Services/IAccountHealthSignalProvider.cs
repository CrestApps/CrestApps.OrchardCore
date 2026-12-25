using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Gives signals of an account's health, such as its open tickets or its overdue invoices. A module that owns the data
/// registers one in a startup that requires Accounts; it computes its signals only from data the viewer may see, and
/// gives none when the viewer may see nothing of it or the account has nothing to measure.
/// </summary>
public interface IAccountHealthSignalProvider
{
    /// <summary>
    /// Lists the signals this provider can give, for the weights under Settings > Accounts.
    /// </summary>
    IReadOnlyList<AccountHealthSignalDescriptor> Describe();

    /// <summary>
    /// Gets the signals of an account, as the viewer may see them.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="viewer">The person looking.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    Task<IReadOnlyList<AccountHealthSignal>> GetSignalsAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);
}

/// <summary>
/// Combines the providers' signals into an account's health score.
/// </summary>
public interface IAccountHealthService
{
    /// <summary>
    /// Lists every signal the providers can give.
    /// </summary>
    IReadOnlyList<AccountHealthSignalDescriptor> Describe();

    /// <summary>
    /// Gets an account's health as the viewer may see it: the weighted average of the signals present.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="viewer">The person looking.</param>
    /// <param name="cancellationToken">The token to stop.</param>
    Task<AccountHealth> GetHealthAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);
}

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
