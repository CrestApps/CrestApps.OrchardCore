using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.Omnichannel.Automation;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Json;
using OrchardCore.Locking;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Automation;

/// <summary>
/// The automated (AI) agent leaves alone the inbound mail another feature takes, such as the service desk taking the mail
/// of an address mapped to a desk, so the agent never answers an e-mail that is already a ticket.
/// </summary>
public sealed class AutomatedAgentRespectsEmailConsumersTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task EmailChannel_AsksTheConsumers_WithoutTakingTheEmail(bool takes, bool expected)
    {
        // Arrange
        var consumer = new Mock<IEmailInboundConsumer>();
        consumer.Setup(value => value.TakesAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(takes);
        var channel = new EmailAutomatedMessagingChannel(Mock.Of<IEmailOptOutService>(), [consumer.Object]);

        // Act
        var taken = await channel.IsTakenElsewhereAsync(Message(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, taken);
        consumer.Verify(value => value.ConsumeAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task Handler_LeavesAMessageTakenElsewhere_BeforeLookingAtIt()
    {
        // Arrange
        var channel = new Mock<IAutomatedMessagingChannel>();
        channel.SetupGet(value => value.Channel).Returns(EmailChannelConstants.ChannelName);
        channel.SetupGet(value => value.ReceivedEventType).Returns(OmnichannelConstants.Events.EmailReceived);
        channel.Setup(value => value.NormalizeAddress(It.IsAny<string>())).Returns((string address) => address);
        channel.Setup(value => value.IsTakenElsewhereAsync(It.IsAny<OmnichannelMessage>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var resolver = new Mock<IMessagingChannelResolver>();
        resolver.Setup(value => value.Get(It.IsAny<string>())).Returns(Mock.Of<IMessagingChannel>());

        var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
        var activities = new Mock<IOmnichannelActivityStore>();

        var handler = new AutomatedConversationHandler(
            [channel.Object],
            resolver.Object,
            Mock.Of<IAIChatSessionManager>(),
            Mock.Of<CrestApps.Core.AI.IAIChatSessionPromptStore>(),
            Mock.Of<IAICompletionService>(),
            Mock.Of<IOmnichannelHandoffTurn>(),
            Mock.Of<IAutomatedConversationGate>(),
            Mock.Of<IAIClientFactory>(),
            Mock.Of<IAIDeploymentManager>(),
            Mock.Of<IAICompletionContextBuilder>(),
            Mock.Of<IAIProfileManager>(),
            Mock.Of<ITemplateService>(),
            endpoints.Object,
            Mock.Of<ISubjectFlowSettingsService>(),
            Mock.Of<IContentManager>(),
            activities.Object,
            [],
            Array.Empty<IMessagingAIConversationStarter>(),
            Mock.Of<ILocalLock>(),
            Mock.Of<ISession>(),
            Mock.Of<IClock>(),
            Options.Create(new DocumentJsonSerializerOptions()),
            Mock.Of<IToolRegistry>(),
            ChannelToolTestServices.CreateGate(),
            ChannelToolTestServices.CreateToolDefinitions(),
            Mock.Of<IOmnichannelConversationContextFactory>(),
            Mock.Of<IUserAccessor>(),
            NullLogger<AutomatedConversationHandler>.Instance,
            new PassThroughStringLocalizer<AutomatedConversationHandler>());

        // Act
        await handler.HandleAsync(new OmnichannelEvent { EventType = OmnichannelConstants.Events.EmailReceived, Message = Message() }, TestContext.Current.CancellationToken);

        // Assert
        endpoints.Verify(value => value.GetByServiceAddressAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
        activities.VerifyNoOtherCalls();
    }

    private static OmnichannelMessage Message()
        => new()
        {
            Channel = EmailChannelConstants.ChannelName,
            IsInbound = true,
            CustomerAddress = "ann@example.com",
            ServiceAddress = "support@example.com",
            Content = "My printer is broken.",
        };
}
