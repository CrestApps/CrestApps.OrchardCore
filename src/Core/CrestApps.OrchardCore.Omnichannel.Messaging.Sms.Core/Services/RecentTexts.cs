using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;

/// <summary>
/// The default <see cref="IRecentTexts"/>, which reads the index of the stored messages.
/// </summary>
public sealed class RecentTexts : IRecentTexts
{
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecentTexts"/> class.
    /// </summary>
    /// <param name="session">The session the messages are read from.</param>
    public RecentTexts(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<bool> HasWrittenAsync(string address, DateTime sinceUtc, CancellationToken cancellationToken = default)
    {
        var number = address?.GetCleanedPhoneNumber();

        if (string.IsNullOrEmpty(number))
        {
            return false;
        }

        return await _session.QueryIndex<OmnichannelMessageIndex>(
                index => index.Channel == OmnichannelConstants.Channels.Sms &&
                    index.CustomerAddress == number &&
                    index.IsInbound &&
                    index.CreatedUtc >= sinceUtc,
                collection: OmnichannelConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken) is not null;
    }
}
