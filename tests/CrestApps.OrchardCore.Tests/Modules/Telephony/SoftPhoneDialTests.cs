using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.Telephony;

/// <summary>
/// Covers what the soft phone asks the server to dial: a number once per request, and the audio test's number.
/// </summary>
public sealed class SoftPhoneDialTests
{
    private const string EchoNumber = "+17025550199";

    [Fact]
    public async Task DialAsync_TheSameRequestTwice_PlacesOneCall()
    {
        // Arrange
        var outbound = new TestOutbound();
        var provider = CreateProvider(outbound);
        var service = CreateService(outbound, provider.Object);

        // Act
        var first = await service.DialAsync(CreateRequest("request-1"), TestContext.Current.CancellationToken);
        var second = await service.DialAsync(CreateRequest("request-1"), TestContext.Current.CancellationToken);
        var another = await service.DialAsync(CreateRequest("request-2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal(TelephonyConstants.ErrorCodes.NotAllowed, second.ErrorCode);
        Assert.True(another.Succeeded);
        provider.Verify(value => value.DialAsync(It.IsAny<DialRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task DialAudioTestAsync_CallsTheNumberOfTheSettings_WhateverThePhoneAskedFor()
    {
        // Arrange
        var outbound = new TestOutbound();
        var provider = CreateProvider(outbound);
        provider.As<IAudioTestProvider>()
            .Setup(value => value.GetAudioTestDestinationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(EchoNumber);
        var service = CreateService(outbound, provider.Object);

        // Act
        var result = await service.DialAudioTestAsync(CreateRequest("request-1", "+14255551212"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        provider.Verify(value => value.DialAsync(It.Is<DialRequest>(request => request.To == EchoNumber), It.IsAny<CancellationToken>()), Times.Once);
        var record = Assert.Single(outbound.Records);
        Assert.Equal(TelephonyOutboundSources.AudioTest, record.Request.SourceKey);
        Assert.Equal("user-1", record.Request.ActorUserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task DialAudioTestAsync_WithoutANumberInTheSettings_CallsNobody(string destination)
    {
        // Arrange
        var outbound = new TestOutbound();
        var provider = CreateProvider(outbound);
        provider.As<IAudioTestProvider>()
            .Setup(value => value.GetAudioTestDestinationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(destination);
        var service = CreateService(outbound, provider.Object);

        // Act
        var result = await service.DialAudioTestAsync(CreateRequest("request-1", "+14255551212"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(outbound.Records);
        provider.Verify(value => value.DialAsync(It.IsAny<DialRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DialAudioTestAsync_ToAnEmergencyNumber_IsRefusedLikeAnyOtherCall()
    {
        // Arrange
        var outbound = new TestOutbound();
        var provider = CreateProvider(outbound);
        provider.As<IAudioTestProvider>()
            .Setup(value => value.GetAudioTestDestinationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("911");
        var service = CreateService(outbound, provider.Object);

        // Act
        var result = await service.DialAudioTestAsync(CreateRequest("request-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        provider.Verify(value => value.DialAsync(It.IsAny<DialRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static DialRequest CreateRequest(string key, string to = "+14255551212")
        => new()
        {
            To = to,
            Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [TelephonyConstants.RequestMetadata.IdempotencyKey] = key,
                [TelephonyConstants.RequestMetadata.SoftPhoneUserId] = "user-1",
            },
        };

    // A provider that uses the permit of every call it places, as the real adapters do.
    private static Mock<ITelephonyCallControlProvider> CreateProvider(TestOutbound outbound)
    {
        var provider = new Mock<ITelephonyCallControlProvider>();

        provider.As<ITelephonyProvider>()
            .SetupGet(value => value.Capabilities)
            .Returns(TelephonyCapabilities.Dial);
        provider
            .Setup(value => value.DialAsync(It.IsAny<DialRequest>(), It.IsAny<CancellationToken>()))
            .Returns<DialRequest, CancellationToken>(async (request, token) =>
            {
                await outbound.Guard.UseAsync(request.Leg, ConsentChannels.Phone, default, token);

                return TelephonyResult.Success(new TelephonyCall { CallId = "call-1", To = request.To });
            });

        return provider;
    }

    private static DefaultTelephonyService CreateService(TestOutbound outbound, object provider)
    {
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver
            .Setup(value => value.GetAsync(It.IsAny<string>()))
            .ReturnsAsync((ITelephonyProvider)provider);

        return new DefaultTelephonyService(
            resolver.Object,
            new StubTelephonyExtensionResolver(),
            DialDestinationPolicyFactory.Create(),
            outbound.Gate,
            outbound.Describer,
            new PassThroughStringLocalizer<DefaultTelephonyService>(),
            NullLogger<DefaultTelephonyService>.Instance);
    }
}
