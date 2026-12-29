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
    [InlineData(1, 0)]
    [InlineData(35, 35)]
    [InlineData(50, null)]
    public async Task ACallTheProviderNoLongerKnows_CountsUntilItWasLastUp(int lastLiveMinutesAgo, int? activeMinutesAgo)
    {
        // Arrange: the provider's word of the end didn't come yet, or never will.
        var source = Create([Call(call => call.LastLiveUtc = _now.AddMinutes(-lastLiveMinutesAgo))], new TelephonyCallLookupResult { Succeeded = true, Found = false });

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(activeMinutesAgo is { } minutes ? _now.AddMinutes(-minutes) : null, active);
    }

    // Some providers only say that the call is alive, which it is while the other side still rings.
    [Theory]
    [InlineData(CallDirection.Outbound, false, false)]
    [InlineData(CallDirection.Outbound, true, true)]
    [InlineData(CallDirection.Inbound, false, true)]
    public async Task AnOutboundCall_CountsOnceItWasAnswered(CallDirection direction, bool answered, bool counts)
    {
        // Arrange
        var call = Call(call =>
        {
            call.Direction = direction;
            call.AnsweredUtc = answered ? call.StartedUtc : null;
        });
        var source = Create([call], new TelephonyCallLookupResult { Succeeded = true, Found = true, Call = new TelephonyCall { State = CallState.Connected } });

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(counts ? _now : null, active);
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
        var unresolved = Create([call], lookup: null, resolves: false);

        // Act
        var active = await refused.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);
        var afterFailure = await failed.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);
        var withoutProvider = await unresolved.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(counts ? _now : null, active);
        Assert.Equal(counts ? _now : null, afterFailure);
        Assert.Equal(counts ? _now : null, withoutProvider);
    }

    [Theory]
    [InlineData(true, 1, 0)]
    [InlineData(false, 1, null)]

    // The site couldn't be reached for a while: the session goes on, so that the phone can report the call again.
    [InlineData(true, 6, 6)]
    [InlineData(true, 45, null)]
    public async Task ACallThePhonePlacedItself_CountsUntilItsLastReport_HoweverLongItLasts(bool connected, int lastReportMinutesAgo, int? activeMinutesAgo)
    {
        // Arrange
        var call = Call(call =>
        {
            call.ProviderName = null;
            call.AnsweredUtc = null;
            call.StartedUtc = _now.AddHours(-5);
        });
        ClientRecordedCallPolicy.MarkAlive(call, connected, _now.AddMinutes(-lastReportMinutesAgo));
        var source = Create([call], new TelephonyCallLookupResult { Succeeded = true, Found = false });

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(activeMinutesAgo is { } minutes ? _now.AddMinutes(-minutes) : null, active);
    }

    [Theory]
    [InlineData(CallOutcome.Completed, true, 10, true)]
    [InlineData(CallOutcome.Completed, true, 50, false)]

    // The connection broke off after they talked.
    [InlineData(CallOutcome.Failed, true, 10, true)]

    // Rang and was never taken.
    [InlineData(CallOutcome.Completed, false, 10, false)]
    [InlineData(CallOutcome.Missed, false, 10, false)]
    [InlineData(CallOutcome.Failed, false, 10, false)]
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

    // Somebody closed the record of a call that nothing stood behind any more: when that was says nothing of the call.
    [Theory]
    [InlineData(null, null)]
    [InlineData(35, 35)]
    public async Task ARecordSomebodyClosed_CountsUntilTheCallWasLastUp(int? lastLiveMinutesAgo, int? activeMinutesAgo)
    {
        // Arrange
        var closed = Call(call =>
        {
            call.Outcome = CallOutcome.Failed;
            call.EndedUtc = _now.AddMinutes(-10);
            call.EndIsUnknown = true;
            call.LastLiveUtc = lastLiveMinutesAgo is { } minutes ? _now.AddMinutes(-minutes) : null;
        });
        var source = Create([], new TelephonyCallLookupResult { Succeeded = true, Found = false }, [closed]);

        // Act
        var active = await source.GetLastActiveUtcAsync(UserId, _lastSeen, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(activeMinutesAgo is { } ago ? _now.AddMinutes(-ago) : null, active);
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
    private static CallSessionActivitySource Create(TelephonyInteraction[] active, TelephonyCallLookupResult lookup, TelephonyInteraction[] recent = null, bool resolves = true)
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
        var resolution = providers.Setup(resolver => resolver.GetAsync("Phone"));

        if (resolves)
        {
            resolution.ReturnsAsync(provider.Object);
        }
        else
        {
            resolution.ThrowsAsync(new InvalidOperationException("Its settings can't be read."));
        }

        return new CallSessionActivitySource(
            store.Object,
            providers.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == _now),
            Options.Create(new TelephonyCoordinationOptions()),
            NullLogger<CallSessionActivitySource>.Instance);
    }
}
