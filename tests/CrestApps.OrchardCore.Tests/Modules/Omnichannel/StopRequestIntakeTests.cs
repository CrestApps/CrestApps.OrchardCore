using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Sms.Handlers;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel;

/// <summary>
/// A request to stop is heard in every text and every automated call: a clear one is recorded once, an unclear one waits
/// for a person.
/// </summary>
public sealed class StopRequestIntakeTests
{
    private const string Number = "+12125550100";
    private const string Contact = "contact";

    [Theory]
    [InlineData("please stop texting me", 1, false)]
    [InlineData("stop by tomorrow at 5", 0, true)]
    [InlineData("yes, tomorrow works", 0, false)]
    public async Task AText_IsHeardWithOrWithoutAConversation(string text, int stops, bool isWaiting)
    {
        // Arrange
        await using var site = await Consent.ConsentChangeSite.CreateAsync(services => services.AddScoped<StopRequestIntake>());
        var contacts = new Mock<IOmnichannelContactPhoneLookup>();
        contacts
            .Setup(lookup => lookup.FindByNumbersAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<OmnichannelContactVersion>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new OmnichannelContactPhoneNumberIndex { ContentItemId = Contact }]);
        var message = new OmnichannelEvent
        {
            EventType = OmnichannelConstants.Events.SmsReceived,
            Message = new OmnichannelMessage { Channel = OmnichannelConstants.Channels.Sms, CustomerAddress = Number, Content = text, IsInbound = true, CreatedUtc = site.NowUtc.AddMinutes(-1) },
        };

        // Act: the carrier delivers it twice.
        for (var i = 0; i < 2; i++)
        {
            await site.UseAsync(services => new SmsStopRequestEventHandler(services.GetRequiredService<StopRequestIntake>(), contacts.Object).HandleAsync(message, TestContext.Current.CancellationToken));
        }

        // Assert
        Assert.Equal(stops, site.Recorded.Count);
        Assert.All(site.Recorded, item => Assert.Equal((ConsentChannels.Sms, Contact, site.NowUtc.AddMinutes(-1)), (item.Channel, item.Change.ContactId, item.Change.ReceivedUtc)));
        Assert.Equal(isWaiting, await site.UseAsync(services => services.GetRequiredService<IStopRequestService>().IsWaitingAsync(Number, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("take me off your list", 1, false)]
    [InlineData("you have the wrong number", 0, true)]
    public async Task WhatWasSaidOnACall_IsReadWhenItEnds(string said, int stops, bool isWaiting)
    {
        // Arrange
        await using var site = await Consent.ConsentChangeSite.CreateAsync(services => services.AddScoped<StopRequestIntake>());
        var activities = new Mock<IOmnichannelActivityStore>();
        activities
            .Setup(store => store.FindByIdAsync("activity", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelActivity { ItemId = "activity", AISessionId = "session", PreferredDestination = Number, ContactContentItemId = Contact });
        var prompts = new Mock<IAIChatSessionPromptStore>();
        prompts
            .Setup(store => store.GetPromptsAsync("session"))
            .ReturnsAsync(
            [
                new AIChatSessionPrompt { Role = ChatRole.Assistant, Content = "Say stop if you want me to stop calling you." },
                new AIChatSessionPrompt { Role = ChatRole.User, Content = said },
            ]);

        // Act
        foreach (var kind in Enum.GetValues<AutomatedVoiceCallObservationKind>())
        {
            await site.UseAsync(services => new SpokenStopRequestObserver(services.GetRequiredService<StopRequestIntake>(), activities.Object, prompts.Object)
                .ObserveAsync(new AutomatedVoiceCallObservation { Kind = kind, ActivityItemId = "activity" }, TestContext.Current.CancellationToken));
        }

        // Assert
        Assert.Equal(stops, site.Recorded.Count);
        Assert.All(site.Recorded, item => Assert.Equal(ConsentChannels.Phone, item.Channel));
        Assert.Equal(isWaiting, await site.UseAsync(services => services.GetRequiredService<IStopRequestService>().IsWaitingAsync(Number, TestContext.Current.CancellationToken)));
    }
}
