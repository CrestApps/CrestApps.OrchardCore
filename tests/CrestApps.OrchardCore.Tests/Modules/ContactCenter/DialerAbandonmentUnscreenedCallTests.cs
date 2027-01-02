using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// A call that is screened for answering machines and ends before the provider said who answered still counts toward the
/// limit on abandoned calls, unless a machine is known to have answered.
/// </summary>
public sealed class DialerAbandonmentUnscreenedCallTests
{
    private static readonly DateTime _answeredUtc = new(2027, 1, 5, 15, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(5, null, true, true)]
    [InlineData(1, null, true, false)]
    [InlineData(5, nameof(AnswerClassification.Machine), false, false)]
    public async Task RecordEndedWithoutAgentAsync_WithoutAVerdict_CountsTheAnswer(int secondsOnTheLine, string classification, bool isAnswered, bool isAbandoned)
    {
        // Arrange
        var interaction = new Interaction
        {
            ItemId = "interaction-1",
            ActivityItemId = "activity-1",
            Direction = InteractionDirection.Outbound,
            AnsweredUtc = _answeredUtc,
        };
        interaction.TechnicalMetadata[DialerCallMetadata.DialerProfileIdKey] = "profile-1";

        if (classification is not null)
        {
            interaction.TechnicalMetadata[ContactCenterConstants.TelephonyMetadata.AnswerClassification] = classification;
        }

        var reader = new Mock<IDialerProfileReader>();
        reader
            .Setup(value => value.FindByIdAsync("profile-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DialerProfile { ItemId = "profile-1", Mode = DialerMode.Progressive });
        var tracker = new DialerAbandonmentTracker(
            Mock.Of<IContactCenterEventPublisher>(),
            reader.Object,
            Mock.Of<IQueueTreatmentProvider>(),
            Mock.Of<ICallSessionManager>(),
            Mock.Of<ISiteService>(),
            Mock.Of<IContactCenterDeadlineScheduler>(),
            Mock.Of<IClock>(),
            NullLogger<DialerAbandonmentTracker>.Instance);

        // Act
        var recorded = await tracker.RecordEndedWithoutAgentAsync(interaction, _answeredUtc.AddSeconds(secondsOnTheLine), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isAbandoned, recorded);
        Assert.Equal(isAbandoned, DialerCallMetadata.IsAbandoned(interaction));
        Assert.Equal(isAnswered ? _answeredUtc : null, DialerCallMetadata.GetLiveAnsweredUtc(interaction));
    }
}
