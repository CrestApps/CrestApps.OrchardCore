using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Approvals;

/// <summary>
/// The approval additions of WP01: the Team approver rule and its minimum, the signed single-use decision links,
/// delegations and the policy simulation.
/// </summary>
public sealed class ApprovalDelegationAndLinkTests
{
    private static readonly DateOnly _today = new(2026, 12, 11);

    [Fact]
    public async Task TeamRule_ReturnsCurrentMembers()
    {
        // Arrange: one member today, one who left yesterday and one who joins tomorrow.
        var members = new List<TeamMember>
        {
            new() { TeamId = "finance", UserId = "pat-id" },
            new() { TeamId = "finance", UserId = "lee-id", EffectiveTo = _today.AddDays(-1) },
            new() { TeamId = "finance", UserId = "kim-id", EffectiveFrom = _today.AddDays(1) },
            new() { TeamId = "finance", UserId = null, StaffMemberId = "staff-without-user" },
        };
        DateOnly? askedFor = null;
        var teams = new Mock<ITeamMembershipService>();

        teams.Setup(service => service.GetMembersAsync("finance", true, It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, bool _, DateOnly? on, CancellationToken _) =>
            {
                askedFor = on;

                return (IReadOnlyList<TeamMember>)members.Where(member => on is null || member.IsEffectiveOn(on.Value)).ToList();
            });

        var provider = new CrestApps.OrchardCore.Approvals.Services.TeamApproverRuleProvider(teams.Object, LocalClock(_today));
        var rule = new ApproverRule { Kind = ApproverRuleKinds.Team, Value = "finance" };

        // Act
        var ids = await provider.GetUserIdsAsync(rule, new ApprovalRequest(), TestContext.Current.CancellationToken);
        var named = await provider.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("pat"), TestContext.Current.CancellationToken);
        var formerNamed = await provider.IsNamedAsync(rule, new ApprovalRequest(), TestSecurity.User("lee"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["pat-id"], ids);
        Assert.Equal(_today, askedFor);
        Assert.True(named);
        Assert.False(formerNamed);
        Assert.Empty(await provider.GetUserIdsAsync(new ApproverRule { Kind = ApproverRuleKinds.Team }, new ApprovalRequest(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TeamRule_MinimumRespected()
    {
        // Arrange: the stage needs one approval, but two of the team the rule names.
        var context = new ApprovalsTestContext();
        var policy = context.Policy();
        policy.Approvers = [];
        policy.Stages = [new ApprovalStage { Title = "Finance", RequiredApprovals = 1, Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Team, Value = "Finance", MinimumApprovals = 2 }] }];
        var request = await context.RequestAsync();

        // Act
        var first = await context.Service.DecideAsync(request, TestSecurity.User("pat"), ApprovalDecisionKind.Approve, null, TestContext.Current.CancellationToken);
        var afterOne = request.Status;
        var second = await context.Service.DecideAsync(request, TestSecurity.User("lee"), ApprovalDecisionKind.Approve, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.Equal(ApprovalStatus.Pending, afterOne);
        Assert.True(second.Succeeded, string.Join(" ", second.Errors));
        Assert.Equal(ApprovalStatus.Approved, request.Status);
    }

    [Fact]
    public async Task DecisionLink_UsedTwice_SecondRefused()
    {
        // Arrange: two approvals needed, so the request is still pending when the link comes back.
        var (context, links, _) = LinkContext();
        context.Policy(requiredApprovals: 2);
        var request = await context.RequestAsync();
        var token = await links.CreateTokenAsync(request, "pat-id", ApprovalDecisionKind.Approve);

        // Act
        var first = await links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);
        var second = await links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.False(second.Succeeded);
        Assert.Contains("already used", Assert.Single(second.Errors), StringComparison.Ordinal);
        Assert.Single(request.Decisions);
        Assert.Equal(ApprovalStatus.Pending, request.Status);
    }

    [Fact]
    public async Task DecisionLink_ClickedTwiceAtOnce_DecidesOnce()
    {
        // Arrange: two stages pat may both decide, so only the link's single use stops a second click from deciding the
        // next stage. The first click waits inside the decision until the second click has come in.
        var (context, links, _) = LinkContext();
        var policy = context.Policy();
        policy.Approvers = [];
        policy.AllowSamePersonAcrossStages = true;
        policy.Stages =
        [
            new ApprovalStage { Title = "Manager", RequiredApprovals = 1, Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "Finance" }] },
            new ApprovalStage { Title = "Finance", RequiredApprovals = 1, Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "Finance" }] },
        ];
        var gate = new GateHandler();
        context.Handlers.Add(gate);
        var request = await context.RequestAsync();
        var token = await links.CreateTokenAsync(request, "pat-id", ApprovalDecisionKind.Approve);

        // Act
        var first = links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);
        await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var second = links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);
        gate.Release.SetResult();
        var results = await Task.WhenAll(first, second);

        // Assert
        Assert.Single(results, result => result.Succeeded);
        Assert.Single(request.Decisions);
        Assert.Equal(ApprovalStatus.Pending, request.Status);
        Assert.Equal(1, request.CurrentStage);
    }

    [Fact]
    public async Task DecisionLink_DecisionRefused_LinkCanBeUsedAgain()
    {
        // Arrange: the type refuses the first decision, as when a rule of the record isn't met yet.
        var (context, links, _) = LinkContext();
        context.Policy();
        var refuse = new RefuseOnceHandler();
        context.Handlers.Add(refuse);
        var request = await context.RequestAsync();
        var token = await links.CreateTokenAsync(request, "pat-id", ApprovalDecisionKind.Approve);

        // Act
        var refused = await links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);
        var again = await links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(again.Succeeded, string.Join(" ", again.Errors));
        Assert.Equal(ApprovalStatus.Approved, request.Status);
    }

    [Fact]
    public async Task DecisionLink_Expired_Refused()
    {
        // Arrange
        var (context, links, clock) = LinkContext();
        context.Policy();
        var request = await context.RequestAsync();
        var token = await links.CreateTokenAsync(request, "pat-id", ApprovalDecisionKind.Approve);

        // Act: the default lifetime is 72 hours.
        clock.Now = clock.Now.AddHours(ApprovalsSettings.DefaultDecisionLinkHours + 1);
        var result = await links.DecideAsync(token, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("expired", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Empty(request.Decisions);
    }

    [Fact]
    public async Task DecisionLink_OfSomeoneElse_OrAlteredOrRejectedWithoutNote_Refused()
    {
        // Arrange
        var (context, links, _) = LinkContext();
        context.Policy();
        var request = await context.RequestAsync();
        var approve = await links.CreateTokenAsync(request, "pat-id", ApprovalDecisionKind.Approve);
        var reject = await links.CreateTokenAsync(request, "pat-id", ApprovalDecisionKind.Reject);

        // Act
        var otherPerson = await links.DecideAsync(approve, TestSecurity.User("lee"), null, TestContext.Current.CancellationToken);
        var altered = await links.DecideAsync(approve + "x", TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);
        var noNote = await links.DecideAsync(reject, TestSecurity.User("pat"), null, TestContext.Current.CancellationToken);
        var rejected = await links.DecideAsync(reject, TestSecurity.User("pat"), "Wrong totals", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(otherPerson.Succeeded);
        Assert.False(altered.Succeeded);
        Assert.False(noNote.Succeeded);
        Assert.True(rejected.Succeeded, string.Join(" ", rejected.Errors));
        Assert.Equal(ApprovalStatus.Rejected, request.Status);
        Assert.Equal(ApprovalDecisionKind.Reject, Assert.Single(request.Decisions).Kind);
    }

    [Theory]
    [InlineData("PayRun", false)]
    [InlineData("payrun", false)]
    [InlineData("Vendor contract", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public async Task RequiresSignIn_KindWithNoRegisteredType_IsTrue(string subjectKind, bool expected)
    {
        // Arrange: only the PayRun type is registered, and this one lets a link alone decide.
        var (context, links, _) = LinkContext();
        context.Policy();
        var request = await context.RequestAsync();

        request.SubjectKind = subjectKind;

        // Act
        var required = links.RequiresSignIn(request);

        // Assert: nobody said a link alone may decide a kind no module registered, such as one a workflow asks for.
        Assert.Equal(expected, required);
        Assert.False(links.RequiresSignIn(null));
    }

    [Fact]
    public void ChangesAndKnowledgeArticles_RequireASignedInDecision()
    {
        // Arrange
        var services = new ServiceCollection();

        new global::CrestApps.OrchardCore.Tickets.Changes.Startup().ConfigureServices(services);
        new global::CrestApps.OrchardCore.KnowledgeBase.Lifecycle.LifecycleApprovalsStartup().ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        // Act
        var types = provider.GetRequiredService<IOptions<ApprovalTypeOptions>>().Value.Types;

        // Assert
        Assert.True(types[global::CrestApps.OrchardCore.Tickets.TicketsCmdbConstants.Changes.ApprovalType].RequireSignedInDecision);
        Assert.True(types[global::CrestApps.OrchardCore.KnowledgeBase.Lifecycle.KnowledgeLifecycleConstants.ApprovalType].RequireSignedInDecision);
    }

    [Fact]
    public async Task Delegation_InRange_AsksDelegate()
    {
        // Arrange: pat hands approvals to sam (not an approver) from yesterday to tomorrow; lee's delegation to max ended.
        var context = new ApprovalsTestContext();
        context.Policy();
        var store = new InMemoryDelegationStore();
        store.Entries.Add(Delegation("d1", "pat", "sam", _today.AddDays(-1), _today.AddDays(1)));
        store.Entries.Add(Delegation("d2", "lee", "max", _today.AddDays(-10), _today.AddDays(-1)));
        var service = DelegatingService(context, store);
        var request = (await service.RequestAsync(new ApprovalSubmission { Policy = "PayRunApproval", SubjectKind = "PayRun", SubjectId = "run-1", Title = "Approve" }, TestSecurity.User("riley"), TestContext.Current.CancellationToken)).Request;

        // Act
        var asked = await service.GetApproverUserIdsAsync(request, TestContext.Current.CancellationToken);
        var maxMay = await service.GetEligibilityAsync(request, TestSecurity.User("max"), TestContext.Current.CancellationToken);
        var decided = await service.DecideAsync(request, TestSecurity.User("sam"), ApprovalDecisionKind.Approve, null, TestContext.Current.CancellationToken);
        var patAfter = await service.GetEligibilityAsync(request, TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("sam-id", asked);
        Assert.DoesNotContain("max-id", asked);
        Assert.False(maxMay.CanDecide);
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        var decision = Assert.Single(request.Decisions);
        Assert.Equal("sam-id", decision.UserId);
        Assert.Equal("pat-id", decision.OnBehalfOfUserId);
        Assert.Equal("pat", decision.OnBehalfOfUserName);
        Assert.Equal(ApprovalStatus.Approved, request.Status);
        Assert.False(patAfter.CanDecide);
    }

    [Fact]
    public async Task Requester_CannotApprove()
    {
        // Arrange: riley asks; pat hands approvals to riley, and riley holds a link made for riley.
        var (context, links, _) = LinkContext();
        context.Policy();
        var store = new InMemoryDelegationStore();
        store.Entries.Add(Delegation("d1", "pat", "riley", _today.AddDays(-1), _today.AddDays(1)));
        var service = DelegatingService(context, store);
        var request = (await service.RequestAsync(new ApprovalSubmission { Policy = "PayRunApproval", SubjectKind = "PayRun", SubjectId = "run-1", Title = "Approve" }, TestSecurity.User("riley"), TestContext.Current.CancellationToken)).Request;
        var token = await links.CreateTokenAsync(request, "riley-id", ApprovalDecisionKind.Approve);

        // Act
        var directly = await service.GetEligibilityAsync(request, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var asked = await service.GetApproverUserIdsAsync(request, TestContext.Current.CancellationToken);
        var byLink = await links.DecideAsync(token, TestSecurity.User("riley"), null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(directly.CanDecide);
        Assert.Contains("asked", directly.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("riley-id", asked);
        Assert.False(byLink.Succeeded);
        Assert.Empty(request.Decisions);
    }

    [Fact]
    public async Task Simulation_ReturnsPolicyAndApprovers_CreatesNothing()
    {
        // Arrange
        var context = new ApprovalsTestContext();
        var policy = context.Policy();
        var store = new InMemoryDelegationStore();
        store.Entries.Add(Delegation("d1", "pat", "sam", _today, _today));
        var simulator = new ApprovalPolicySimulator(
            new ApprovalPolicyResolver(context.PolicyManager, context.Types),
            context.Directory,
            new ApprovalDelegationService(store, LocalClock(_today), RecipeRoundTrip.Localizer<ApprovalDelegationService>()),
            RecipeRoundTrip.Localizer<ApprovalPolicySimulator>());

        // Act
        var simulation = await simulator.SimulateAsync(new ApprovalSubmission { Policy = "PayRunApproval", SubjectKind = "PayRun", Amount = 1200m, Currency = "USD" }, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var missing = await simulator.SimulateAsync(new ApprovalSubmission { Policy = "Missing", SubjectKind = "PayRun" }, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(simulation.Succeeded, string.Join(" ", simulation.Errors));
        Assert.Same(policy, simulation.Policy);
        var stage = Assert.Single(simulation.Stages);
        Assert.Equal(["kim-id", "lee-id", "pat-id", "sam-id"], stage.Approvers.Select(approver => approver.UserId).Order(StringComparer.Ordinal));
        Assert.Equal("pat-id", stage.Approvers.Single(approver => approver.UserId == "sam-id").OnBehalfOfUserId);
        Assert.False(missing.Succeeded);
        Assert.Empty(context.Store.Entries);
        Assert.Empty(context.Observer.Changes);
    }

    private static (ApprovalsTestContext Context, ApprovalDecisionLinks Links, MutableClock Clock) LinkContext()
    {
        // Tokens carry real expiry times, so the links work with a clock near the real one.
        var clock = new MutableClock { Now = DateTime.UtcNow };
        var context = new ApprovalsTestContext { Now = clock.Now };
        var services = new ServiceCollection()
            .AddSingleton(new SignedTokenService(new EphemeralDataProtectionProvider(), clock))
            .AddSingleton<IApprovalService>(context.Service)
            .AddSingleton<IApprovalRequestManager>(context.Manager)
            .AddSingleton<IApprovalCommitter>(new NoopApprovalCommitter())
            .AddSingleton<IApprovalTypeCatalog>(context.Types)
            .AddSingleton<IDistributedLock>(context.Locks)
            .AddSingleton(RecipeRoundTrip.Localizer<ApprovalDecisionLinks>())
            .BuildServiceProvider();
        var links = ActivatorUtilities.CreateInstance<ApprovalDecisionLinks>(services);

        return (context, links, clock);
    }

    private static ApprovalService DelegatingService(ApprovalsTestContext context, InMemoryDelegationStore store)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(entry => entry.UtcNow).Returns(() => context.Now);

        return new ApprovalService(
            context.Manager,
            context.PolicyManager,
            context.Directory,
            new ApprovalPolicyResolver(context.PolicyManager, context.Types),
            context.Types,
            context.Access,
            context.Observers,
            context.Locks,
            new NoopApprovalCommitter(),
            clock.Object,
            new ApprovalDelegationService(store, LocalClock(_today), RecipeRoundTrip.Localizer<ApprovalDelegationService>()),
            RecipeRoundTrip.Localizer<ApprovalService>());
    }

    private static ApprovalDelegation Delegation(string id, string from, string to, DateOnly startsOn, DateOnly endsOn)
        => new()
        {
            ItemId = id,
            DelegatorUserId = from + "-id",
            DelegatorName = from,
            DelegateUserId = to + "-id",
            DelegateName = to,
            StartsOn = startsOn,
            EndsOn = endsOn,
        };

    private static ILocalClock LocalClock(DateOnly today)
    {
        var clock = new Mock<ILocalClock>();
        clock.Setup(entry => entry.GetLocalNowAsync()).ReturnsAsync(new DateTimeOffset(today.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero));

        return clock.Object;
    }

    private sealed class MutableClock : IClock
    {
        public DateTime Now { get; set; }

        public DateTime UtcNow => Now;

        public ITimeZone[] GetTimeZones()
            => [];

        public ITimeZone GetTimeZone(string timeZone)
            => null;

        public ITimeZone GetSystemTimeZone()
            => null;

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => dateTimeOffset;
    }

    // Holds the first decision until released, after saying it came in.
    private sealed class GateHandler : CrestApps.OrchardCore.Approvals.Services.ApprovalTypeHandlerBase
    {
        private int _calls;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                Entered.SetResult();
                await Release.Task;
            }
        }
    }

    private sealed class RefuseOnceHandler : CrestApps.OrchardCore.Approvals.Services.ApprovalTypeHandlerBase
    {
        private int _calls;

        public override Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                context.Refuse("Not yet.");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryDelegationStore : InMemoryCatalog<ApprovalDelegation>, IApprovalDelegationStore
    {
        public Task<IReadOnlyList<ApprovalDelegation>> ListAsync(string delegatorUserId, string delegateUserId, DateOnly endsOnOrAfter, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ApprovalDelegation>>(Entries
                .Where(entry => string.IsNullOrEmpty(delegatorUserId) || entry.DelegatorUserId == delegatorUserId)
                .Where(entry => string.IsNullOrEmpty(delegateUserId) || entry.DelegateUserId == delegateUserId)
                .Where(entry => entry.EndsOn >= endsOnOrAfter)
                .ToList());
    }
}
