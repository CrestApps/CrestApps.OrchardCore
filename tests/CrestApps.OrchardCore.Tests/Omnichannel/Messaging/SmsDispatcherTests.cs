using CrestApps.OrchardCore.Tests.Omnichannel.Messaging;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Infrastructure;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

public class SmsDispatcherTests
{
    [Fact]
    public async Task ResolveProviderName_PrefersTheNumbersPinnedProvider()
    {
        var dispatcher = CreateDispatcher(
            endpointProvider: "Telnyx",
            smsDefault: "AzureCommunicationServices");

        var resolved = await dispatcher.ResolveProviderNameAsync("+15553334444", TestContext.Current.CancellationToken);

        Assert.Equal("Telnyx", resolved);
    }

    [Fact]
    public async Task ResolveProviderName_FallsBackToTenantSmsDefault_WhenNumberHasNoProvider()
    {
        var dispatcher = CreateDispatcher(
            endpointProvider: null,
            smsDefault: "AzureCommunicationServices");

        var resolved = await dispatcher.ResolveProviderNameAsync("+15553334444", TestContext.Current.CancellationToken);

        Assert.Equal("AzureCommunicationServices", resolved);
    }

    [Fact]
    public async Task SendAsync_RoutesThroughTheResolvedProvider()
    {
        var provider = new Mock<ISmsProvider>();
        provider.Setup(p => p.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var dispatcher = CreateDispatcher(
            endpointProvider: "Telnyx",
            smsDefault: null,
            resolver: name => name == "Telnyx" ? provider.Object : null);

        var result = await dispatcher.SendPermittedAsync(new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "hi" }, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        provider.Verify(p => p.SendAsync(It.Is<SmsMessage>(m => m.From == "+15553334444"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendAsync_Fails_WhenNoProviderResolves()
    {
        var dispatcher = CreateDispatcher(endpointProvider: null, smsDefault: null);

        var result = await dispatcher.SendPermittedAsync(new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "hi" }, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task SendAsync_WhenTheProviderSaysTheRecipientOptedOut_RecordsTheContactsOptOut()
    {
        // Arrange
        // A provider with its own opt-out management blocks a number that texted STOP. Every later send to it is
        // refused the same way, so the contact is recorded as opted out, exactly as an inbound STOP records it.
        var provider = new Mock<ISmsProvider>();
        provider.Setup(p => p.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                SmsProviderRefusalScope.Report(OmnichannelConstants.SmsErrorCodes.RecipientOptedOut);

                return Result.Failed(new LocalizedString("unsubscribed", "Attempt to send to unsubscribed recipient"));
            });

        var contact = new ContentItem { ContentItemId = "contact-1", ContentType = "Customer" };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(m => m.GetAsync("contact-1", It.IsAny<VersionOptions>())).ReturnsAsync(contact);

        var dispatcher = CreateDispatcher("Twilio", smsDefault: null, name => provider.Object, contentManager, contactContentItemId: "contact-1");

        // Act
        var result = await dispatcher.SendPermittedAsync(new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(OmnichannelConstants.SmsErrorCodes.RecipientOptedOut, result.ErrorCode);
        Assert.True(contact.TryGet<OmnichannelContactPart>(out var part) && part.DoNotSms);
        contentManager.Verify(m => m.UpdateAsync(contact), Times.Once);
    }

    [Fact]
    public async Task SendAsync_WhenADispatchProviderReportsTheOptOut_RecordsTheContactsOptOut()
    {
        // Arrange
        var provider = new Mock<ISmsProvider>();
        provider.As<ISmsDispatchProvider>()
            .Setup(p => p.DispatchAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MessageDispatchResult { Succeeded = false, ErrorCode = OmnichannelConstants.SmsErrorCodes.RecipientOptedOut });

        var contact = new ContentItem { ContentItemId = "contact-1", ContentType = "Customer" };
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(m => m.GetAsync("contact-1", It.IsAny<VersionOptions>())).ReturnsAsync(contact);

        var dispatcher = CreateDispatcher("Telnyx", smsDefault: null, name => provider.Object, contentManager, contactContentItemId: "contact-1");

        // Act
        await dispatcher.SendPermittedAsync(new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(contact.TryGet<OmnichannelContactPart>(out var part) && part.DoNotSms);
    }

    [Fact]
    public async Task SendAsync_WhenTheProviderSaysAnUnknownRecipientOptedOut_RecordsTheOptOutAgainstTheNumber()
    {
        // Arrange
        // Bug: with no contact holding the number, the opt-out was only logged, so the number kept being texted.
        var provider = new Mock<ISmsProvider>();
        provider.As<ISmsDispatchProvider>()
            .Setup(p => p.DispatchAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MessageDispatchResult { Succeeded = false, ErrorCode = OmnichannelConstants.SmsErrorCodes.RecipientOptedOut });

        var optOutResolver = new CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms.SharedNumberOptOutResolver();
        var dispatcher = CreateDispatcher("Telnyx", smsDefault: null, name => provider.Object, optOutResolver: optOutResolver);

        // Act
        await dispatcher.SendPermittedAsync(new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        var optOut = Assert.Single(optOutResolver.AddressOptOuts);
        Assert.Equal(OmnichannelConstants.Channels.Sms, optOut.Channel);
        Assert.Equal("+15551112222", optOut.Address);
        Assert.Equal(SmsDispatcher.ProviderRefusalOptOutSource, optOut.Source);
    }

    [Fact]
    public async Task SendAsync_WhenTheProviderRefusesForAnotherReason_LeavesTheContactAlone()
    {
        // Arrange
        var provider = new Mock<ISmsProvider>();
        provider.Setup(p => p.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failed(new LocalizedString("invalid", "Invalid To")));

        var contentManager = new Mock<IContentManager>();
        var dispatcher = CreateDispatcher("Twilio", smsDefault: null, name => provider.Object, contentManager, contactContentItemId: "contact-1");

        // Act
        var result = await dispatcher.SendPermittedAsync(new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(result.ErrorCode);
        contentManager.Verify(m => m.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SendAsync_WithPictures_RefusesAProviderThatCannotSendThem_RatherThanSendingTheTextAlone()
    {
        // A text-only provider would deliver "here is the photo" without the photo. The send is refused with a reason
        // that is never retried, so the bubble shows the failure instead.
        var provider = new Mock<ISmsProvider>();
        provider.As<ISmsDispatchProvider>();

        var dispatcher = CreateDispatcher("Twilio", smsDefault: null, name => provider.Object);

        var result = await dispatcher.SendPermittedAsync(
            new SmsMessage { From = "+15553334444", To = "+15551112222", Body = "here is the photo" },
            ["https://site.test/messaging/attachments/a/image.jpg"],
            TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal(OmnichannelConstants.SmsErrorCodes.MediaNotSupported, result.ErrorCode);
        Assert.False(OutboundDeliveryState.CanRetry(1, result.ErrorCode));
        provider.Verify(p => p.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendAsync_WithPictures_HandsTheLinksToAMediaProvider()
    {
        var provider = new Mock<ISmsProvider>();
        var media = provider.As<ISmsMediaDispatchProvider>();
        media.Setup(p => p.DispatchAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageDispatchResult.Success("provider-message-1"));

        var dispatcher = CreateDispatcher("Telnyx", smsDefault: null, name => provider.Object);

        var result = await dispatcher.SendPermittedAsync(
            new SmsMessage { From = "+15553334444", To = "+15551112222", Body = string.Empty },
            ["https://site.test/messaging/attachments/a/image.jpg"],
            TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        media.Verify(
            p => p.DispatchAsync(
                It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(),
                It.Is<IReadOnlyList<string>>(urls => urls.Count == 1 && urls[0] == "https://site.test/messaging/attachments/a/image.jpg"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static SmsDispatcher CreateDispatcher(
        string endpointProvider,
        string smsDefault,
        Func<string, ISmsProvider> resolver = null,
        Mock<IContentManager> contentManager = null,
        string contactContentItemId = null,
        IEnumerable<ISmsMediaSender> mediaSenders = null,
        IContactOptOutResolver optOutResolver = null)
    {
        var endpointManager = new Mock<IOmnichannelChannelEndpointManager>();
        endpointManager.Setup(m => m.GetByServiceAddressAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelChannelEndpoint { Channel = "SMS", Value = "+15553334444", ProviderName = endpointProvider });

        var providerResolver = new Mock<ISmsProviderResolver>();
        providerResolver.Setup(r => r.GetAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => TestOutbound.Allowing.Guarded(resolver?.Invoke(name)));

        var site = new Mock<ISite>();
        site.Setup(s => s.GetOrCreate<SmsSettings>()).Returns(new SmsSettings { DefaultProviderName = smsDefault });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(s => s.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var contactResolver = new Mock<IMessagingContactResolver>();
        contactResolver.Setup(r => r.ResolveContactContentItemIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(contactContentItemId));

        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(DateTime.UtcNow);

        // The real router, so these tests keep proving the number-pin -> tenant-default resolution the dispatcher
        // now shares with automated SMS.
        var providerRouter = new SmsProviderRouter(
            endpointManager.Object,
            providerResolver.Object,
            siteService.Object,
            NullLogger<SmsProviderRouter>.Instance);

        return new SmsDispatcher(
            providerRouter,
            contactResolver.Object,
            (contentManager ?? new Mock<IContentManager>()).Object,
            optOutResolver ?? new CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms.SharedNumberOptOutResolver(),
            clock.Object,
            RedactorProviderFactory.Create(),
            mediaSenders ?? [],
            NullLogger<SmsDispatcher>.Instance);
    }
}
