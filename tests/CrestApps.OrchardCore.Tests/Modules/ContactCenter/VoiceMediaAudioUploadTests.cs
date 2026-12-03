using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The voice media editor uploads a clip's audio through <see cref="VoiceMediaAudioUpload"/>. These tests pin what the
/// editor did before the code moved there: audio over 20 MB, of a format the library does not take, or with nowhere to
/// keep it is refused before anything is stored; audio that could not be stored leaves the clip as it was; and stored
/// audio points the clip at the active provider's copy, under the clip's own name prefix.
/// </summary>
public sealed class VoiceMediaAudioUploadTests
{
    private readonly Mock<IVoiceMediaProvisioningService> _provisioning = new();
    private readonly VoiceMediaItem _item = new() { ItemId = "clip-1", ProviderName = "OldProvider", MediaReference = "old-reference" };

    public VoiceMediaAudioUploadTests()
    {
        _provisioning.SetupGet(service => service.CanUpload).Returns(true);
    }

    /// <summary>
    /// Audio over 20 MB is refused, and nothing is stored.
    /// </summary>
    [Fact]
    public async Task UploadAsync_ForAudioOverTwentyMegabytes_IsRefused()
    {
        // Act
        var result = await UploadAsync(VoiceMediaAudioUpload.MaxAudioBytes + 1, "audio/mpeg");

        // Assert
        Assert.Equal(VoiceMediaAudioUploadStatus.TooLarge, result.Status);
        Assert.False(result.Succeeded);
        AssertNothingStored();
    }

    /// <summary>
    /// Audio of a format the library does not take is refused, and nothing is stored.
    /// </summary>
    [Theory]
    [InlineData("video/mp4")]
    [InlineData("application/octet-stream")]
    [InlineData(null)]
    public async Task UploadAsync_ForAnUnsupportedFormat_IsRefused(string contentType)
    {
        // Act
        var result = await UploadAsync(1_024, contentType);

        // Assert
        Assert.Equal(VoiceMediaAudioUploadStatus.UnsupportedFormat, result.Status);
        AssertNothingStored();
    }

    /// <summary>
    /// The library takes MP3, WAV, WebM and Ogg audio, whatever the case of the type.
    /// </summary>
    [Theory]
    [InlineData("audio/mpeg")]
    [InlineData("audio/mp3")]
    [InlineData("AUDIO/WAV")]
    [InlineData("audio/x-wav")]
    [InlineData("audio/wave")]
    [InlineData("audio/webm")]
    [InlineData("audio/ogg")]
    public void IsAllowedContentType_TakesTheLibrarysFormats(string contentType)
        => Assert.True(VoiceMediaAudioUpload.IsAllowedContentType(contentType));

    /// <summary>
    /// With neither media storage nor a provider that hosts media, the upload is refused, and nothing is stored.
    /// </summary>
    [Fact]
    public async Task UploadAsync_WithNowhereToKeepTheAudio_IsRefused()
    {
        // Arrange
        _provisioning.SetupGet(service => service.CanUpload).Returns(false);

        // Act
        var result = await UploadAsync(VoiceMediaAudioUpload.MaxAudioBytes, "audio/mpeg");

        // Assert
        Assert.Equal(VoiceMediaAudioUploadStatus.Unavailable, result.Status);
        AssertNothingStored();
    }

    /// <summary>
    /// Audio that could not be stored anywhere fails, and the clip keeps pointing at its old audio.
    /// </summary>
    [Fact]
    public async Task UploadAsync_WhenNothingCouldBeStored_LeavesTheClip()
    {
        // Arrange
        _provisioning.Setup(service => service.StoreAsync(It.IsAny<IVoiceMediaAsset>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VoiceMediaStoreResult());

        // Act
        var result = await UploadAsync(1_024, "audio/mpeg");

        // Assert
        Assert.Equal(VoiceMediaAudioUploadStatus.Failed, result.Status);
        Assert.Equal(("OldProvider", "old-reference"), (_item.ProviderName, _item.MediaReference));
    }

    /// <summary>
    /// Stored audio points the clip at the provider's copy, and was stored under the clip's name prefix.
    /// </summary>
    [Fact]
    public async Task UploadAsync_WhenStored_PointsTheClipAtTheProvidersCopy()
    {
        // Arrange
        var stored = new VoiceMediaStoreResult { MasterStored = true, ProviderName = "Telnyx", ProviderReference = "new-reference", ProviderUploadFailed = false };
        _provisioning.Setup(service => service.StoreAsync(_item, It.IsAny<Stream>(), "audio/mpeg", "mp3", "cc-voice-media", It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);

        // Act
        var result = await UploadAsync(1_024, "audio/mpeg");

        // Assert
        Assert.Equal(VoiceMediaAudioUploadStatus.Stored, result.Status);
        Assert.True(result.Succeeded);
        Assert.Same(stored, result.Store);
        Assert.Equal(("Telnyx", "new-reference"), (_item.ProviderName, _item.MediaReference));
    }

    /// <summary>
    /// Audio kept only as a master copy leaves the clip with no provider copy.
    /// </summary>
    [Fact]
    public async Task UploadAsync_WhenOnlyTheMasterIsStored_LeavesNoProviderCopy()
    {
        // Arrange
        _provisioning.Setup(service => service.StoreAsync(It.IsAny<IVoiceMediaAsset>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VoiceMediaStoreResult { MasterStored = true, ProviderName = "Telnyx", ProviderUploadFailed = true });

        // Act
        var result = await UploadAsync(1_024, "audio/mpeg");

        // Assert
        Assert.Equal(VoiceMediaAudioUploadStatus.Stored, result.Status);
        Assert.True(result.Store.ProviderUploadFailed);
        Assert.Null(_item.ProviderName);
        Assert.Null(_item.MediaReference);
    }

    private async Task<VoiceMediaAudioUploadResult> UploadAsync(long length, string contentType)
    {
        await using var audio = new MemoryStream([1, 2, 3]);

        return await VoiceMediaAudioUpload.UploadAsync(_provisioning.Object, _item, audio, length, contentType, "mp3", TestContext.Current.CancellationToken);
    }

    private void AssertNothingStored()
    {
        _provisioning.Verify(service => service.StoreAsync(It.IsAny<IVoiceMediaAsset>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(("OldProvider", "old-reference"), (_item.ProviderName, _item.MediaReference));
    }
}
