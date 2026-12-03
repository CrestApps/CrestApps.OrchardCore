using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Services;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The shared voicemail page shows whether a message has a recording, and how long it is, through
/// <see cref="SharedVoicemailRecordingInfo"/>. These tests pin what the page showed before the code moved there: a
/// recording needs both its reference and its stored copy, and the length is the provider's when it gave one, otherwise
/// the time from voicemail to hang-up.
/// </summary>
public sealed class SharedVoicemailRecordingInfoTests
{
    private static readonly DateTime _received = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    /// <summary>
    /// A message has a recording only when its interaction names one and holds its stored copy.
    /// </summary>
    [Fact]
    public void HasRecording_NeedsTheReferenceAndTheStoredCopy()
    {
        // Act and Assert
        Assert.True(SharedVoicemailRecordingInfo.HasRecording(Call("recording-1", storageReference: "media-1")));
        Assert.False(SharedVoicemailRecordingInfo.HasRecording(Call(null, storageReference: "media-1")));
        Assert.False(SharedVoicemailRecordingInfo.HasRecording(Call("recording-1", storageReference: "")));
        Assert.False(SharedVoicemailRecordingInfo.HasRecording(Call("recording-1", storageReference: null)));
        Assert.False(SharedVoicemailRecordingInfo.HasRecording(null));
    }

    /// <summary>
    /// The provider's own length is used, rounded, when it gave one that is not negative.
    /// </summary>
    [Theory]
    [InlineData("42.6", 43)]
    [InlineData("0", 0)]
    public void GetDurationSeconds_UsesTheProvidersLength(string reported, int expected)
    {
        // Arrange
        var interaction = Call("recording-1", "media-1");
        interaction.TechnicalMetadata[ContactCenterConstants.RecordingMetadata.DurationSeconds] = reported;
        interaction.EndedUtc = _received.AddMinutes(5);

        // Act
        var seconds = SharedVoicemailRecordingInfo.GetDurationSeconds(interaction, new SharedVoicemail { ReceivedUtc = _received });

        // Assert
        Assert.Equal(expected, seconds);
    }

    /// <summary>
    /// Without the provider's length, the time from voicemail to hang-up is used; without that, there is none.
    /// </summary>
    [Fact]
    public void GetDurationSeconds_OtherwiseUsesTheTimeToHangUp()
    {
        // Arrange
        var interaction = Call("recording-1", "media-1");
        interaction.TechnicalMetadata[ContactCenterConstants.RecordingMetadata.DurationSeconds] = "-3";
        interaction.EndedUtc = _received.AddSeconds(75.4);

        // Act
        var timed = SharedVoicemailRecordingInfo.GetDurationSeconds(interaction, new SharedVoicemail { ReceivedUtc = _received });
        var endedBefore = SharedVoicemailRecordingInfo.GetDurationSeconds(interaction, new SharedVoicemail { ReceivedUtc = _received.AddMinutes(10) });
        var notReceived = SharedVoicemailRecordingInfo.GetDurationSeconds(interaction, new SharedVoicemail());

        // Assert
        Assert.Equal(75, timed);
        Assert.Null(endedBefore);
        Assert.Null(notReceived);
    }

    private static Interaction Call(string recordingReference, string storageReference)
    {
        var interaction = new Interaction { RecordingReference = recordingReference };

        if (storageReference is not null)
        {
            interaction.TechnicalMetadata[ContactCenterConstants.RecordingMetadata.StorageReference] = storageReference;
        }

        return interaction;
    }
}
