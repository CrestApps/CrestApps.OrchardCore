using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.FollowUps;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Moq;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// When the notices of a subscription start and end: once per failure and per trial, whatever else happens to it meanwhile.
/// </summary>
public sealed class SubscriptionFollowUpSchedulerTests
{
    private static readonly DateTime _now = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<FollowUp> _stored = [];
    private readonly List<FollowUpRequest> _scheduled = [];
    private readonly List<string> _canceled = [];
    private readonly Mock<IFollowUpService> _followUps = new();

    public SubscriptionFollowUpSchedulerTests()
    {
        _followUps
            .Setup(service => service.ListBySubjectAsync(new RecordRef(SubscriptionConstants.RecordKind, "sub-1"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _stored);
        _followUps
            .Setup(service => service.ScheduleAsync(It.IsAny<FollowUpRequest>(), It.IsAny<CancellationToken>()))
            .Callback((FollowUpRequest request, CancellationToken _) => _scheduled.Add(request));
        _followUps
            .Setup(service => service.CancelAsync(It.IsAny<string>(), It.IsAny<RecordRef>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string kind, RecordRef _, string _, CancellationToken _) => _canceled.Add(kind));
    }

    [Fact]
    public async Task AFailedRenewal_StartsTheNoticeAndTheWarning()
    {
        // Act
        await ChangeAsync(PastDue(), SubscriptionStatus.Active);

        // Assert
        Assert.Equal(
            [(SubscriptionFollowUpKinds.PastDue, _now), (SubscriptionFollowUpKinds.GraceEnding, _now.AddDays(7))],
            _scheduled.Select(request => (request.Kind, request.AnchorUtc)));
        Assert.All(_scheduled, request => Assert.Equal(new PartyRef(PartyKinds.User, "owner-1"), request.Recipient));
        Assert.Empty(_canceled);
    }

    [Theory]
    [InlineData(FollowUpState.Active)]
    [InlineData(FollowUpState.Completed)]
    [InlineData(FollowUpState.Canceled)]
    public async Task AnotherReportOfTheSameFailure_StartsNothing(FollowUpState state)
    {
        // Arrange: also when somebody stopped the notices by hand.
        Store(SubscriptionFollowUpKinds.PastDue, _now, state);
        Store(SubscriptionFollowUpKinds.GraceEnding, _now.AddDays(7), state);

        // Act
        await ChangeAsync(PastDue(), SubscriptionStatus.PastDue);

        // Assert
        Assert.Empty(_scheduled);
    }

    [Fact]
    public async Task ANewFailure_StartsAgain()
    {
        // Arrange
        Store(SubscriptionFollowUpKinds.PastDue, _now.AddMonths(-1), FollowUpState.Canceled);

        // Act
        await ChangeAsync(PastDue(), SubscriptionStatus.Active);

        // Assert
        Assert.Contains(_scheduled, request => request.Kind == SubscriptionFollowUpKinds.PastDue);
    }

    [Fact]
    public async Task AFailureTheProviderReportsFirst_StartsTheNotices_OnceItsDaysAreKnown()
    {
        // Arrange: the provider's status comes before the failed payment.
        var subscription = PastDue();
        subscription.PastDueSinceUtc = null;
        subscription.GraceEndsUtc = null;
        await ChangeAsync(subscription, SubscriptionStatus.Active);
        Assert.Empty(_scheduled);

        // Act
        await ChangeAsync(PastDue(), SubscriptionStatus.PastDue);

        // Assert
        Assert.Equal(2, _scheduled.Count);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.Canceled)]
    [InlineData(SubscriptionStatus.Expired)]
    [InlineData(SubscriptionStatus.Paused)]
    public async Task OnceItIsNotOverdue_TheOpenNoticesEnd(SubscriptionStatus status)
    {
        // Arrange
        Store(SubscriptionFollowUpKinds.PastDue, _now, FollowUpState.Completed);
        Store(SubscriptionFollowUpKinds.GraceEnding, _now.AddDays(7), FollowUpState.Active);
        var subscription = PastDue();
        subscription.Status = status;

        // Act
        await ChangeAsync(subscription, SubscriptionStatus.PastDue);

        // Assert
        Assert.Equal([SubscriptionFollowUpKinds.GraceEnding], _canceled);
        Assert.Empty(_scheduled);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task ATrial_IsToldToEnd_UnlessItDoesntGoOn(bool cancelAtPeriodEnd, int expected)
    {
        // Arrange: a guest's trial.
        var subscription = new Subscription { ItemId = "sub-1", OwnerKind = CustomerOwnerKind.Guest, OwnerId = "guest-1", Status = SubscriptionStatus.Trialing, TrialEndsUtc = _now.AddDays(14), CancelAtPeriodEnd = cancelAtPeriodEnd };

        // Act
        await ChangeAsync(subscription, SubscriptionStatus.Incomplete);

        // Assert
        Assert.Equal(expected, _scheduled.Count);
        Assert.All(_scheduled, request => Assert.Equal((SubscriptionFollowUpKinds.TrialEnding, _now.AddDays(14), new PartyRef(PartyKinds.Guest, "guest-1")), (request.Kind, request.AnchorUtc, request.Recipient)));
    }

    private Task ChangeAsync(Subscription subscription, SubscriptionStatus before)
        => new SubscriptionFollowUpScheduler(_followUps.Object, new PassThroughStringLocalizer<SubscriptionFollowUpScheduler>())
            .ChangedAsync(new SubscriptionLifecycleContext(subscription, before));

    private void Store(string kind, DateTime anchorUtc, FollowUpState state)
        => _stored.Add(new FollowUp { Kind = kind, AnchorUtc = anchorUtc, State = state });

    private static Subscription PastDue()
        => new()
        {
            ItemId = "sub-1",
            OwnerId = "owner-1",
            Status = SubscriptionStatus.PastDue,
            PastDueSinceUtc = _now,
            GraceEndsUtc = _now.AddDays(7),
        };
}
