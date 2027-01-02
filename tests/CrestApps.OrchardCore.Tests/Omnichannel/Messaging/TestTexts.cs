using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using CrestApps.OrchardCore.Tests.OutboundRules;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// The workspace's real text sender over a real gate, for tests of what sends and what is sent through.
/// </summary>
internal static class TestTexts
{
    /// <summary>
    /// Creates the sender.
    /// </summary>
    /// <param name="dispatcher">Takes the texts that are allowed.</param>
    /// <param name="outbound">The gate, or nothing for one that allows everything.</param>
    /// <param name="wroteLately">Whether the person texted the site lately.</param>
    /// <param name="campaigns">The campaigns.</param>
    public static ISmsTextSender Sender(
        ISmsDispatcher dispatcher,
        TestOutbound outbound = null,
        bool wroteLately = true,
        ICatalog<OmnichannelCampaign> campaigns = null)
    {
        var recentTexts = new Mock<IRecentTexts>();
        recentTexts.Setup(texts => texts.HasWrittenAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(wroteLately);

        return new SmsTextSender(
            dispatcher,
            (outbound ?? TestOutbound.Allowing).Texts,
            campaigns ?? Mock.Of<ICatalog<OmnichannelCampaign>>(),
            Mock.Of<IMessagingContactResolver>(),
            recentTexts.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == TestOutbound.NowUtc));
    }

    /// <summary>
    /// Sends a text with a permit of the gate that allows everything.
    /// </summary>
    public static async Task<MessageDispatchResult> SendPermittedAsync(
        this ISmsDispatcher dispatcher,
        SmsMessage message,
        IReadOnlyList<string> mediaUrls,
        CancellationToken cancellationToken)
        => await dispatcher.SendAsync(message, await TestOutbound.Allowing.PermitAsync(message), mediaUrls, cancellationToken);

    /// <summary>
    /// Sends a text with a permit of the gate that allows everything.
    /// </summary>
    public static async Task<MessageDispatchResult> SendPermittedAsync(
        this ISmsDispatcher dispatcher,
        SmsMessage message,
        CancellationToken cancellationToken)
        => await dispatcher.SendAsync(message, await TestOutbound.Allowing.PermitAsync(message), cancellationToken);
}
