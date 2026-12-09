using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Core.Services;

/// <summary>
/// Tells what still uses one of the business's own numbers or addresses, so it is not deleted from under them: a
/// subject flow, an activity or activity load that has not been worked, an entry point, a queue, a default address
/// setting, or the agents that dial out or text from it. Each module that keeps a reference to an address registers one.
/// </summary>
public interface IOmnichannelAddressUsageProvider
{
    /// <summary>
    /// Describes what uses the address, in short plain words such as <c>the entry point 'Main line'</c>.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses; empty when this module does not use the address.</returns>
    Task<IReadOnlyList<string>> GetUsesAsync(OmnichannelChannelEndpoint address, CancellationToken cancellationToken = default);
}

/// <summary>
/// Asks every <see cref="IOmnichannelAddressUsageProvider"/> what uses an address.
/// </summary>
public static class OmnichannelAddressUsage
{
    /// <summary>
    /// Gets everything that still uses the address.
    /// </summary>
    /// <param name="providers">The registered providers.</param>
    /// <param name="address">The address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses of every module; empty when nothing uses it.</returns>
    public static async Task<IReadOnlyList<string>> GetUsesAsync(
        IEnumerable<IOmnichannelAddressUsageProvider> providers,
        OmnichannelChannelEndpoint address,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        var uses = new List<string>();

        foreach (var provider in providers ?? [])
        {
            uses.AddRange(await provider.GetUsesAsync(address, cancellationToken));
        }

        return uses;
    }
}
