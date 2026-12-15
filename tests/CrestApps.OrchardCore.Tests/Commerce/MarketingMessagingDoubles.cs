using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Outreach.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Commerce;

/// <summary>
/// Campaigns are sent as messaging broadcasts are, through the Email Messaging Channel: these doubles stand in for the
/// messaging send path, keep what each e-mail was sent with, and give the business one e-mail address to send from.
/// </summary>
internal static class MarketingMessagingDoubles
{
    public const string SenderAddress = "news@store.example.com";

    /// <summary>
    /// Registers the messaging outreach sender over a conversation service that records each send in <paramref name="sent"/>
    /// and accepts it, or refuses it, and the business's e-mail addresses. An e-mail to <paramref name="hold"/> is held
    /// back as the sending address's limits hold one: not sent, and queued for the messaging outbox.
    /// </summary>
    public static void AddMessagingSender(IServiceCollection services, List<MessagingDirectSendRequest> sent, bool succeeds = true, bool hasAddress = true, string hold = null)
    {
        var conversations = new Mock<IMessagingConversationService>();
        conversations
            .Setup(service => service.SendDirectAsync(It.IsAny<MessagingDirectSendRequest>(), It.IsAny<CancellationToken>()))
            .Callback<MessagingDirectSendRequest, CancellationToken>((request, _) => sent.Add(request))
            .ReturnsAsync((MessagingDirectSendRequest request, CancellationToken _) =>
            {
                if (hold is not null && string.Equals(request.ContactAddress, hold, StringComparison.Ordinal))
                {
                    return new MessagingSendResult
                    {
                        Succeeded = false,
                        Message = new OmnichannelMessage { DeliveryStatus = MessageDeliveryStatus.Queued.ToString() },
                        Error = "The address is at its sending limit.",
                    };
                }

                return new MessagingSendResult
                {
                    Succeeded = succeeds,
                    Message = new OmnichannelMessage { DeliveryStatus = (succeeds ? MessageDeliveryStatus.Sent : MessageDeliveryStatus.Failed).ToString() },
                    Error = succeeds ? null : "The server refused the e-mail.",
                };
            });

        services.AddSingleton(conversations.Object);
        services.AddSingleton(Mock.Of<IMessagingChannelResolver>());
        services.AddSingleton(EndpointManager(hasAddress));
        services.AddOutreachChannelSender<MessagingOutreachChannelSender>();
    }

    /// <summary>
    /// Returns the business's addresses: one e-mail address, or none, and a phone number that is not for e-mail.
    /// </summary>
    public static IOmnichannelChannelEndpointManager EndpointManager(bool hasAddress = true)
    {
        var addresses = new List<OmnichannelChannelEndpoint>
        {
            new() { ItemId = "phone", Value = "+15550100", Capabilities = [OmnichannelConstants.Channels.Sms] },
        };

        if (hasAddress)
        {
            addresses.Add(new OmnichannelChannelEndpoint { ItemId = "news", DisplayText = "Store News", Value = SenderAddress, Capabilities = [OmnichannelConstants.Channels.Email] });
        }

        var manager = new Mock<IOmnichannelChannelEndpointManager>();
        manager.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(addresses);

        return manager.Object;
    }
}
