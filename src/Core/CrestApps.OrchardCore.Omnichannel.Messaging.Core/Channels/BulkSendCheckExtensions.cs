namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;

/// <summary>
/// Asks every registered <see cref="IBulkSendCheck"/> at once.
/// </summary>
public static class BulkSendCheckExtensions
{
    /// <summary>
    /// Returns the first reason any check gives why the address can't send bulk mail, or <see langword="null"/> when none
    /// does, or when there is no address to check.
    /// </summary>
    /// <param name="checks">The registered checks.</param>
    /// <param name="channel">The channel, such as <c>Email</c>.</param>
    /// <param name="serviceAddress">The address the mail would be sent from.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The reason, for people, or <see langword="null"/>.</returns>
    public static async Task<string> FindProblemAsync(this IEnumerable<IBulkSendCheck> checks, string channel, string serviceAddress, CancellationToken cancellationToken = default)
    {
        if (checks is null || string.IsNullOrWhiteSpace(channel) || string.IsNullOrWhiteSpace(serviceAddress))
        {
            return null;
        }

        foreach (var check in checks)
        {
            if (await check.CheckAsync(channel, serviceAddress, cancellationToken) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }
}
