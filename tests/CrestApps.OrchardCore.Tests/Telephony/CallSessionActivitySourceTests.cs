using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Telephony;

/// <summary>
/// Which calls keep the session of the person on them open.
/// </summary>
public sealed class CallSessionActivitySourceTests
{
    private const string UserId = "ana";

    private static readonly DateTime _now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _lastSeen = _now.AddMinutes(-40);

    [Theory]
    [InlineData(CallState.Connected, false, true)]
    [InlineData(CallState.OnHold, false, true)]
    [InlineData(CallState.Ringing, false, false)]
    [InlineData(CallState.Connecting, false, false)]
    [InlineData(CallState.Disconnected, false, false)]

    // Ringing the person: the provider only sees the caller's side, which is connected.
    [InlineData(CallState.Connected, true, false)]
    public async Task ACallCounts_WhileThePersonIsOnIt(CallState state, bool awaitingAnswer, bool counts)
    {
        // Arrange
        var call = Call(call => call.AwaitingAnswer = awaitingAnswer);
        var source = Create([call], new TelephonyCallLookupResult { Succeeded = true, Found = true, Call = new TelephonyCall { State = state } });

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(counts ? _now : null, active);
    }

    [Fact]
    public async Task ARecordWithoutAnEnd_DoesNotCount_WhenTheProviderNoLongerKnowsTheCall()
    {
        // Arrange
        var source = Create([Call()], new TelephonyCallLookupResult { Succeeded = true, Found = false });

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(active);
    }

    [Theory]
    [InlineData(60, true, true)]
    [InlineData(60, false, false)]
    [InlineData(241, true, false)]
    public async Task WhenTheProviderCannotSay_ACallThatWasAnsweredCounts_ForFourHours(int minutesAgo, bool answered, bool counts)
    {
        // Arrange
        var call = Call(call =>
        {
            call.StartedUtc = _now.AddMinutes(-minutesAgo);
            call.AnsweredUtc = answered ? call.StartedUtc : null;
        });
        var refused = Create([call], new TelephonyCallLookupResult { Succeeded = false, Error = "Unavailable" });
        var failed = Create([call], lookup: null);

        // Act
        var active = await refused.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);
        var afterFailure = await failed.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(counts ? _now : null, active);
        Assert.Equal(counts ? _now : null, afterFailure);
    }

    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(false, 1, false)]
    [InlineData(true, 6, false)]
    public async Task ACallThePhonePlacedItself_CountsWhileThePhoneReportsIt(bool connected, int lastReportMinutesAgo, bool counts)
    {
        // Arrange
        var call = Call(call =>
        {
            call.ProviderName = null;
            call.AnsweredUtc = null;
        });
        ClientRecordedCallPolicy.MarkAlive(call, connected, _now.AddMinutes(-lastReportMinutesAgo));
        var source = Create([call], new TelephonyCallLookupResult { Succeeded = true, Found = false });

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(counts ? _now : null, active);
    }

    [Theory]
    [InlineData(CallOutcome.Completed, true, 10, true)]
    [InlineData(CallOutcome.Completed, true, 50, false)]

    // Rang and was never taken, or its record was closed because nothing stood behind it.
    [InlineData(CallOutcome.Completed, false, 10, false)]
    [InlineData(CallOutcome.Missed, false, 10, false)]
    [InlineData(CallOutcome.Failed, true, 10, false)]
    public async Task TheIdleTimeStarts_WhenTheLastCallThePersonWasOnEnded(CallOutcome outcome, bool answered, int endedMinutesAgo, bool counts)
    {
        // Arrange
        var ended = Call(call =>
        {
            call.Outcome = outcome;
            call.AnsweredUtc = answered ? call.StartedUtc : null;
            call.EndedUtc = _now.AddMinutes(-endedMinutesAgo);
        });
        var source = Create([], new TelephonyCallLookupResult { Succeeded = true, Found = false }, [ended]);

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(counts ? ended.EndedUtc : null, active);
    }

    private static TelephonyInteraction Call(Action<TelephonyInteraction> configure = null)
    {
        var call = new TelephonyInteraction
        {
            InteractionId = "interaction",
            CallId = "call",
            ProviderName = "Phone",
            UserId = UserId,
            Outcome = CallOutcome.InProgress,
            StartedUtc = _now.AddMinutes(-60),
            AnsweredUtc = _now.AddMinutes(-60),
        };

        configure?.Invoke(call);

        return call;
    }

    // Without an answer, the provider fails.
    private static CallSessionActivitySource Create(TelephonyInteraction[] active, TelephonyCallLookupResult lookup, TelephonyInteraction[] recent = null)
    {
        var store = new Mock<ITelephonyInteractionStore>();
        store.Setup(calls => calls.GetActiveByUserAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(active);
        store.Setup(calls => calls.GetRecentAsync(UserId, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(recent ?? active);

        var provider = new Mock<ITelephonyProvider>();
        var state = provider.As<ITelephonyCallStateProvider>().Setup(phone => phone.GetCallStateAsync("call", It.IsAny<CancellationToken>()));

        if (lookup is null)
        {
            state.ThrowsAsync(new HttpRequestException("Unavailable"));
        }
        else
        {
            state.ReturnsAsync(lookup);
        }

        var providers = new Mock<ITelephonyProviderResolver>();
        providers.Setup(resolver => resolver.GetAsync("Phone")).ReturnsAsync(provider.Object);

        return new CallSessionActivitySource(
            store.Object,
            providers.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == _now),
            Options.Create(new TelephonyCoordinationOptions()),
            NullLogger<CallSessionActivitySource>.Instance);
    }
}
