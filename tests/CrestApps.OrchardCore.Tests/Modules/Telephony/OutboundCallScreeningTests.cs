using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Core.OutboundRules;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.Telephony;

#pragma warning disable CS0618 // The screeners of other modules go on working.

public sealed class OutboundCallScreeningTests
{
    [Fact]
    public async Task DialAsync_WhenAScreenerDenies_DoesNotReachTheProvider()
    {
        // Arrange
        var provider = new RecordingCallControlProvider();
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver
            .Setup(r => r.GetAsync(It.IsAny<string>()))
            .ReturnsAsync(provider);

        var screener = new StubScreener(OutboundCallScreeningResult.Deny("do-not-call", "The destination is on a do-not-call list."));
        var screeningService = new DefaultOutboundCallScreeningService([screener]);

        var outbound = new TestOutbound([new CallScreenersRule()], [new CallScreenersFactSource(screeningService)]);

        var service = new DefaultTelephonyService(
            resolver.Object,
            new StubTelephonyExtensionResolver(),
            DialDestinationPolicyFactory.Create(),
            outbound.Gate,
            outbound.Describer,
            new PassThroughStringLocalizer<DefaultTelephonyService>(),
            NullLogger<DefaultTelephonyService>.Instance);

        // Act
        var result = await service.DialAsync(new DialRequest { To = "+14255551212" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(OutboundReasonCodes.ScreenerRefused, result.Error);
        Assert.Equal("do-not-call", Assert.Single(outbound.Records).Results.Single(item => item.RuleId == "call-screeners").Detail);
        Assert.False(provider.DialWasCalled);
    }

    [Fact]
    public async Task DialAsync_WhenEveryScreenerAllows_ReachesTheProvider()
    {
        // Arrange
        var provider = new RecordingCallControlProvider();
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver
            .Setup(r => r.GetAsync(It.IsAny<string>()))
            .ReturnsAsync(provider);

        var screeningService = new DefaultOutboundCallScreeningService([new StubScreener(OutboundCallScreeningResult.Allow())]);

        var outbound = new TestOutbound([new CallScreenersRule()], [new CallScreenersFactSource(screeningService)]);

        var service = new DefaultTelephonyService(
            resolver.Object,
            new StubTelephonyExtensionResolver(),
            DialDestinationPolicyFactory.Create(),
            outbound.Gate,
            outbound.Describer,
            new PassThroughStringLocalizer<DefaultTelephonyService>(),
            NullLogger<DefaultTelephonyService>.Instance);

        // Act
        var result = await service.DialAsync(new DialRequest { To = "+14255551212" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.True(provider.DialWasCalled);
    }

    [Fact]
    public async Task ScreeningService_WithNoScreeners_Allows()
    {
        // Arrange
        var screeningService = new DefaultOutboundCallScreeningService([]);

        // Act
        var result = await screeningService.ScreenAsync(
            new OutboundCallScreeningContext { Request = new DialRequest { To = "+14255551212" } },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.IsAllowed);
    }

    [Fact]
    public async Task ScreeningService_ReturnsTheFirstDenial()
    {
        // Arrange
        var allowing = new StubScreener(OutboundCallScreeningResult.Allow());
        var denying = new StubScreener(OutboundCallScreeningResult.Deny("calling-window", "Outside the calling window."));
        var screeningService = new DefaultOutboundCallScreeningService([allowing, denying]);

        // Act
        var result = await screeningService.ScreenAsync(
            new OutboundCallScreeningContext { Request = new DialRequest { To = "+14255551212" } },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsAllowed);
        Assert.Equal("calling-window", result.Reason);
    }

    [Fact]
    public async Task ScreeningService_WhenAScreenerReturnsNoVerdict_FailsClosed()
    {
        // Arrange
        var screeningService = new DefaultOutboundCallScreeningService([new NullScreener()]);

        // Act
        var result = await screeningService.ScreenAsync(
            new OutboundCallScreeningContext { Request = new DialRequest { To = "+14255551212" } },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsAllowed);
    }

    [Fact]
    public async Task DialAsync_WhenAScreenerReturnsNoVerdict_DoesNotReachTheProvider()
    {
        // Arrange
        var provider = new RecordingCallControlProvider();
        var resolver = new Mock<ITelephonyProviderResolver>();
        resolver
            .Setup(r => r.GetAsync(It.IsAny<string>()))
            .ReturnsAsync(provider);

        var screeningService = new DefaultOutboundCallScreeningService([new NullScreener()]);

        var outbound = new TestOutbound([new CallScreenersRule()], [new CallScreenersFactSource(screeningService)]);

        var service = new DefaultTelephonyService(
            resolver.Object,
            new StubTelephonyExtensionResolver(),
            DialDestinationPolicyFactory.Create(),
            outbound.Gate,
            outbound.Describer,
            new PassThroughStringLocalizer<DefaultTelephonyService>(),
            NullLogger<DefaultTelephonyService>.Instance);

        // Act
        var result = await service.DialAsync(new DialRequest { To = "+14255551212" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(provider.DialWasCalled);
    }

    private sealed class StubScreener : IOutboundCallScreener
    {
        private readonly OutboundCallScreeningResult _result;

        public StubScreener(OutboundCallScreeningResult result)
        {
            _result = result;
        }

        public Task<OutboundCallScreeningResult> ScreenAsync(OutboundCallScreeningContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(_result);
    }

    private sealed class NullScreener : IOutboundCallScreener
    {
        public Task<OutboundCallScreeningResult> ScreenAsync(OutboundCallScreeningContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<OutboundCallScreeningResult>(null);
    }

    private sealed class RecordingCallControlProvider : ITelephonyProvider, ITelephonyCallControlProvider
    {
        public bool DialWasCalled { get; private set; }

        public Microsoft.Extensions.Localization.LocalizedString Name => new("Recording", "Recording");

        public TelephonyCapabilities Capabilities => TelephonyCapabilities.Dial;

        public Task<TelephonyResult> DialAsync(DialRequest request, CancellationToken cancellationToken = default)
        {
            DialWasCalled = true;

            return Task.FromResult(TelephonyResult.Success());
        }

        public Task<TelephonyResult> HangupAsync(CallReference call, CancellationToken cancellationToken = default)
            => Task.FromResult(TelephonyResult.Success());
    }
}
