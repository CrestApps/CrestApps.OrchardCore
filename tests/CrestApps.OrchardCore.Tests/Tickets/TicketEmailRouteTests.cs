using System.Security.Cryptography;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The requester e-mails of a ticket that came by e-mail: they leave through the e-mail dispatcher from the address it
/// came to, reply to the thread's latest e-mail with its references, carry the ticket's signed reference, and the
/// acknowledgement is marked as an automatic reply. The address's suppression list, pauses and limits hold for them. A
/// ticket that did not come by e-mail goes the usual way.
/// </summary>
public sealed class TicketEmailRouteTests
{
    [Fact]
    public async Task AnAnswer_LeavesFromTheAddress_InTheThread_WithTheReference()
    {
        // Arrange
        var kit = new Kit();
        var item = new TicketEmailOutboxItem { TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2", Kind = TicketsConstants.EmailKinds.Reply, To = "ann@example.com", Subject = "[T-1001] Laptop", Html = "<p>Please restart it.</p>" };

        // Act
        var sent = await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TicketEmailRouteOutcome.Sent, sent.Outcome);
        Assert.Equal(EmailSendKind.Reply, Assert.Single(kit.Evaluated));
        kit.Governor.Verify(value => value.RecordSentAsync(It.IsAny<OmnichannelChannelEndpoint>(), "ann@example.com", kit.Thread.LastMessageId, false, It.IsAny<CancellationToken>()), Times.Once);

        var message = Assert.Single(kit.Sent);
        Assert.Equal("support@contoso.com", message.FromAddress);
        Assert.Equal("Contoso Support", message.FromName);
        Assert.Equal("ann@example.com", message.ToAddress);
        Assert.Equal("Re: Laptop will not start", message.Subject);
        Assert.Equal("CAF2@mail.example.com", message.InReplyTo);
        Assert.Equal(["CAF1@mail.example.com", "CAF2@mail.example.com"], message.References);
        Assert.Contains(kit.Reference, message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains(kit.Reference, message.TextBody, StringComparison.Ordinal);
        Assert.EndsWith("@contoso.com", message.MessageId, StringComparison.Ordinal);
        Assert.False(message.Headers.ContainsKey("Auto-Submitted"));
        Assert.Equal(message.MessageId, kit.Thread.LastMessageId);
    }

    [Fact]
    public async Task TheAcknowledgement_IsMarkedAutomatic()
    {
        // Arrange
        var kit = new Kit();
        var item = new TicketEmailOutboxItem { TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2", Kind = TicketsConstants.EmailKinds.Received, To = "ann@example.com", Subject = "We received your request", Html = "<p>Thanks.</p>" };

        // Act
        await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        var message = Assert.Single(kit.Sent);
        Assert.Equal("auto-replied", message.Headers["Auto-Submitted"]);
        Assert.Equal("We received your request", message.Subject);
        Assert.Equal(EmailSendKind.Automated, Assert.Single(kit.Evaluated));
    }

    [Fact]
    public async Task ASuppressedRequester_IsRefused_AndNothingIsSent()
    {
        // Arrange
        var kit = new Kit { Decision = EmailSendDecision.Refuse(new LocalizedString("x", "The address is on the suppression list.")) };
        var item = new TicketEmailOutboxItem { TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2", Kind = TicketsConstants.EmailKinds.Reply, To = "ann@example.com", Subject = "x", Html = "<p>x</p>" };

        // Act
        var result = await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TicketEmailRouteOutcome.Refused, result.Outcome);
        Assert.Equal("The address is on the suppression list.", result.Reason);
        Assert.Empty(kit.Sent);
        Assert.Equal("CAF2@mail.example.com", kit.Thread.LastMessageId);
    }

    [Fact]
    public async Task ARequesterTheServerRefuses_IsRefused_AndTheFailureIsRecorded()
    {
        // Arrange
        var kit = new Kit
        {
            Answer = new MessageDispatchResult
            {
                Succeeded = false,
                ErrorCode = OmnichannelConstants.MessagingErrorCodes.RecipientRejected,
                Errors = [new LocalizedString("x", "The mail server refused the recipient (550): 5.1.1 User unknown")],
            },
        };
        var item = new TicketEmailOutboxItem { TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2", Kind = TicketsConstants.EmailKinds.Reply, To = "ann@example.com", Subject = "x", Html = "<p>x</p>" };

        // Act
        var result = await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TicketEmailRouteOutcome.Refused, result.Outcome);
        kit.Governor.Verify(value => value.RecordFailureAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<EmailAddressSettings>(), "ann@example.com", EmailFailureKind.HardBounce, It.IsAny<string>(), false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AnAcknowledgement_WhileTheAddressIsAtItsLimit_IsHeld()
    {
        // Arrange
        var retryAfter = new DateTime(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);
        var kit = new Kit { Decision = EmailSendDecision.Defer(retryAfter, new LocalizedString("x", "The address is at its hourly limit.")) };
        var item = new TicketEmailOutboxItem { TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2", Kind = TicketsConstants.EmailKinds.Received, To = "ann@example.com", Subject = "x", Html = "<p>x</p>" };

        // Act
        var result = await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TicketEmailRouteOutcome.Held, result.Outcome);
        Assert.Equal(retryAfter, result.RetryAfterUtc);
        Assert.Empty(kit.Sent);
    }

    [Fact]
    public async Task AnAddressThatCannotSend_LeavesTheEmailToTheUsualWay_WithTheReference()
    {
        // Arrange
        var kit = new Kit { Answer = MessageDispatchResult.Failed("Connection refused") };
        var item = new TicketEmailOutboxItem { TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2", Kind = TicketsConstants.EmailKinds.Reply, To = "ann@example.com", Subject = "x", Html = "<p>x</p>" };

        // Act
        var result = await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TicketEmailRouteOutcome.NotTaken, result.Outcome);
        Assert.Contains(kit.Reference, item.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATicketThatDidNotComeByEmail_GoesTheUsualWay()
    {
        // Arrange
        var kit = new Kit();
        var item = new TicketEmailOutboxItem { TicketId = "portalticket000000000000001", Kind = TicketsConstants.EmailKinds.Reply, To = "ann@example.com", Subject = "x", Html = "<p>x</p>" };

        // Act
        var sent = await kit.Route.TrySendAsync(item, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TicketEmailRouteOutcome.NotTaken, sent.Outcome);
        Assert.Empty(kit.Sent);
        Assert.Empty(kit.Evaluated);
    }

    private sealed class Kit
    {
        public Kit()
        {
            Thread = new TicketEmailThread
            {
                TicketId = "4hq1k2m3n4p5r6s7t8v9w0x1y2",
                AddressId = "address-support",
                Subject = "Laptop will not start",
                LastMessageId = "CAF2@mail.example.com",
                References = ["CAF1@mail.example.com", "CAF2@mail.example.com"],
            };

            var threads = new Mock<ITicketEmailThreads>();
            threads.Setup(value => value.GetThreadAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => id == Thread.TicketId ? Thread : null);
            threads.Setup(value => value.RecordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), true, It.IsAny<CancellationToken>()))
                .Callback((string _, string _, string messageId, string _, bool _, CancellationToken _) => Thread.LastMessageId = messageId)
                .ReturnsAsync(Thread);

            var hasher = new Mock<IKeyedHasher>();
            hasher.Setup(value => value.Hash(It.IsAny<string>(), It.IsAny<string>()))
                .Returns((string purpose, string text) => Convert.ToHexStringLower(HMACSHA256.HashData("tenant-key"u8.ToArray(), Encoding.UTF8.GetBytes(purpose + "\n" + text))));
            var references = new TicketEmailReferences(hasher.Object);
            Reference = references.Create(Thread.TicketId);

            var mappings = new InMemoryCatalog<TicketEmailAddress>();
            mappings.Entries.Add(new TicketEmailAddress { ItemId = "mapping-1", Name = "IT", AddressId = "address-support", DeskId = "desk-it", Enabled = true });

            var endpoint = new OmnichannelChannelEndpoint { ItemId = "address-support", Value = "support@contoso.com", Capabilities = [OmnichannelConstants.Channels.Email] };
            endpoint.Put(new EmailAddressSettings { SenderName = "Contoso Support", TransportName = EmailChannelConstants.Transports.Smtp });

            var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
            endpoints.Setup(manager => manager.FindByIdAsync("address-support", It.IsAny<CancellationToken>())).ReturnsAsync(endpoint);
            endpoints.Setup(manager => manager.GetByServiceAddressAsync(OmnichannelConstants.Channels.Email, "support@contoso.com", It.IsAny<CancellationToken>())).ReturnsAsync(endpoint);

            Governor.Setup(value => value.EvaluateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<EmailAddressSettings>(), It.IsAny<string>(), It.IsAny<EmailSendKind>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .Callback((OmnichannelChannelEndpoint _, EmailAddressSettings _, string _, EmailSendKind kind, bool _, CancellationToken _) => Evaluated.Add(kind))
                .ReturnsAsync(() => Decision);

            var transport = new Mock<IEmailTransport>();
            transport.SetupGet(value => value.Name).Returns(EmailChannelConstants.Transports.Smtp);
            transport.SetupGet(value => value.SupportsHeaders).Returns(true);
            transport.SetupGet(value => value.DisplayName).Returns(new LocalizedString("SMTP", "SMTP"));
            transport.Setup(value => value.SendAsync(It.IsAny<EmailTransportMessage>(), It.IsAny<EmailAddressSettings>(), It.IsAny<CancellationToken>()))
                .Callback((EmailTransportMessage message, EmailAddressSettings _, CancellationToken _) => Sent.Add(message))
                .ReturnsAsync(() => Answer);

            var dispatcher = new EmailDispatcher(
                endpoints.Object,
                [transport.Object],
                Mock.Of<IMessagingAttachmentStore>(),
                Mock.Of<IUnsubscribeLinks>(),
                Governor.Object,
                Mock.Of<ISession>(),
                NullLogger<EmailDispatcher>.Instance,
                new PassThroughStringLocalizer<EmailDispatcher>());

            Route = new TicketEmailRoute(threads.Object, references, mappings, endpoints.Object, dispatcher, NullLogger<TicketEmailRoute>.Instance);
        }

        public Mock<IEmailSendingGovernor> Governor { get; } = new();

        public EmailSendDecision Decision { get; init; } = EmailSendDecision.Allow();

        public MessageDispatchResult Answer { get; init; } = MessageDispatchResult.Success(null);

        public List<EmailSendKind> Evaluated { get; } = [];

        public TicketEmailThread Thread { get; }

        public string Reference { get; }

        public List<EmailTransportMessage> Sent { get; } = [];

        public TicketEmailRoute Route { get; }
    }
}
