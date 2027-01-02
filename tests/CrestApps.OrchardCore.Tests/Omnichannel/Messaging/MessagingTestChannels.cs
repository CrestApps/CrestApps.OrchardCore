using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Sms;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// Builds the channel registry the workspace services resolve channels from, around the real SMS channel, so a test
/// drives the workspace exactly as a tenant with the SMS channel enabled does and asserts on the SMS that left.
/// </summary>
internal static class MessagingTestChannels
{
    /// <summary>
    /// Answers every address with the same routing, as the entry point that answers it would.
    /// </summary>
    public static IMessagingInboundRoutingResolver RoutingResolver(MessagingInboundRouting routing = null)
    {
        var resolver = new Mock<IMessagingInboundRoutingResolver>();

        resolver
            .Setup(r => r.ResolveAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OmnichannelChannelEndpoint address, string _, CancellationToken _) => address is null ? null : routing);

        return resolver.Object;
    }

    /// <summary>
    /// A dispatcher that accepts every message.
    /// </summary>
    public static Mock<ISmsDispatcher> AcceptingDispatcher()
    {
        var dispatcher = new Mock<ISmsDispatcher>();

        dispatcher
            .Setup(d => d.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Success());

        return dispatcher;
    }

    /// <summary>
    /// Creates the SMS channel over the specified dispatcher.
    /// </summary>
    public static SmsMessagingChannel Sms(ISmsDispatcher dispatcher, ISession session = null, IContactOptOutResolver optOutResolver = null)
        => new(new Lazy<ISmsTextSender>(() => TestTexts.Sender(dispatcher)), session ?? Mock.Of<ISession>(), new PassThroughStringLocalizer<SmsMessagingChannel>(), Mock.Of<IOmnichannelContactTypeProvider>(), new DefaultPhoneNumberService(), global::CrestApps.OrchardCore.Tests.Modules.Omnichannel.TestContactMethods.Accessor, ContactPhoneTestStore.CreateEmptyLookup(), global::CrestApps.OrchardCore.Tests.Doubles.ConsentDoubles.Over(optOutResolver ?? new SharedNumberOptOutResolver()));

    /// <summary>
    /// Creates a registry holding only the SMS channel over the specified dispatcher.
    /// </summary>
    public static IMessagingChannelResolver Resolver(ISmsDispatcher dispatcher, ISession session = null)
        => new MessagingChannelResolver([Sms(dispatcher, session)]);

    /// <summary>
    /// Creates a registry holding the specified channels.
    /// </summary>
    public static IMessagingChannelResolver Resolver(params IMessagingChannel[] channels)
        => new MessagingChannelResolver(channels);

    private sealed class PassThroughStringLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
