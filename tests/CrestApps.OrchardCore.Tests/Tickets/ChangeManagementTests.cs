using CrestApps.Core;
using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Tests.Approvals;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Approvals;
using CrestApps.OrchardCore.Tickets.Changes.Drivers;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Change management on tickets (WP11-T05): the change life cycle and the ticket status category of each state; a
/// normal change waits for every stage of its CAB; a standard change from a template skips approval; an emergency
/// change is implemented at once and closed only once its approval after implementation is decided; and changes on the
/// same configuration item in crossing windows are reported as overlapping.
/// </summary>
public sealed class ChangeManagementTests
{
    [Fact]
    public void StateMachine_FollowsTheChangeFlow()
    {
        // Arrange
        var machine = ChangeStateMachine.Transitions;

        // Act and assert: the diagram of plan M07 G.
        Assert.True(machine.CanMove(ChangeState.Draft, ChangeState.Assessment));
        Assert.True(machine.CanMove(ChangeState.Assessment, ChangeState.AwaitingApproval));
        Assert.True(machine.CanMove(ChangeState.Assessment, ChangeState.Scheduled));
        Assert.True(machine.CanMove(ChangeState.Assessment, ChangeState.Implementing));
        Assert.True(machine.CanMove(ChangeState.AwaitingApproval, ChangeState.Rejected));
        Assert.True(machine.CanMove(ChangeState.Implementing, ChangeState.BackedOut));
        Assert.True(machine.CanMove(ChangeState.BackedOut, ChangeState.Review));
        Assert.True(machine.CanMove(ChangeState.Rejected, ChangeState.Closed));
        Assert.False(machine.CanMove(ChangeState.Draft, ChangeState.Scheduled));
        Assert.False(machine.CanMove(ChangeState.AwaitingApproval, ChangeState.Scheduled));
        Assert.False(machine.CanMove(ChangeState.Implemented, ChangeState.Closed));
        Assert.True(machine.IsTerminal(ChangeState.Closed));
        Assert.Equal(ChangeState.AwaitingApproval, ChangeStateMachine.AfterAssessment(ChangeType.Normal));
        Assert.Equal(ChangeState.Scheduled, ChangeStateMachine.AfterAssessment(ChangeType.Standard));
        Assert.Equal(ChangeState.Implementing, ChangeStateMachine.AfterAssessment(ChangeType.Emergency));
        Assert.Equal(TicketStatusCategory.New, ChangeStateMachine.CategoryOf(ChangeState.Draft));
        Assert.Equal(TicketStatusCategory.OnHold, ChangeStateMachine.CategoryOf(ChangeState.AwaitingApproval));
        Assert.Equal(TicketStatusCategory.Open, ChangeStateMachine.CategoryOf(ChangeState.Implementing));
        Assert.Equal(TicketStatusCategory.Solved, ChangeStateMachine.CategoryOf(ChangeState.Rejected));
        Assert.Equal(TicketStatusCategory.Closed, ChangeStateMachine.CategoryOf(ChangeState.Closed));
    }

    [Fact]
    public async Task Normal_AllCabStages()
    {
        // Arrange: a CAB policy for normal changes, two stages, each a team.
        var harness = new ChangeHarness();
        harness.Approvals.Directory.People["team-cab-1"] = ["pat"];
        harness.Approvals.Directory.People["team-cab-2"] = ["lee"];
        harness.AddPolicy("NormalCab", [ChangeType.Normal], "team-cab-1", "team-cab-2");
        harness.AddChange("c-1", ChangeType.Normal, answers: new() { ["outage"] = "Yes", ["tested"] = "No" });

        // Act
        var submitted = await harness.Changes.MoveAsync("c-1", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var request = await harness.Approvals.Manager.FindByIdAsync(harness.Part("c-1").ApprovalRequestId, TestContext.Current.CancellationToken);
        var afterFirst = await harness.Approvals.Service.DecideAsync(request, TestSecurity.User("pat"), ApprovalDecisionKind.Approve, "Stage one", TestContext.Current.CancellationToken);
        var stateAfterFirst = harness.Part("c-1").State;
        var afterSecond = await harness.Approvals.Service.DecideAsync(afterFirst.Request, TestSecurity.User("lee"), ApprovalDecisionKind.Approve, "Stage two", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal(ChangeRisk.High, harness.Part("c-1").Risk);
        Assert.Equal(6, harness.Part("c-1").RiskScore);
        Assert.True(afterFirst.Succeeded, string.Join(" ", afterFirst.Errors));
        Assert.Equal(ChangeState.AwaitingApproval, stateAfterFirst);
        Assert.True(afterSecond.Succeeded, string.Join(" ", afterSecond.Errors));
        Assert.Equal(ApprovalStatus.Approved, afterSecond.Request.Status);
        Assert.Equal(ChangeState.Approved, harness.Part("c-1").State);
        Assert.Equal(ChangeApprovalOutcome.Approved, harness.Part("c-1").ApprovalOutcome);
        Assert.Equal(TicketStatusCategory.Open, harness.Ticket("c-1").GetOrCreate<TicketPart>().StatusCategory);
        Assert.Equal(["Open", "OnHold", "Open"], harness.Tickets.StatusMoves["c-1"]);
    }

    [Fact]
    public async Task Normal_RejectedByAStage_IsRejected()
    {
        // Arrange
        var harness = new ChangeHarness();
        harness.Approvals.Directory.People["team-cab-1"] = ["pat"];
        harness.AddPolicy("NormalCab", [ChangeType.Normal], "team-cab-1");
        harness.AddChange("c-2", ChangeType.Normal);
        await harness.Changes.MoveAsync("c-2", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var request = await harness.Approvals.Manager.FindByIdAsync(harness.Part("c-2").ApprovalRequestId, TestContext.Current.CancellationToken);

        // Act
        var rejected = await harness.Approvals.Service.DecideAsync(request, TestSecurity.User("pat"), ApprovalDecisionKind.Reject, "Not this week", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(rejected.Succeeded, string.Join(" ", rejected.Errors));
        Assert.Equal(ChangeState.Rejected, harness.Part("c-2").State);
        Assert.Equal(TicketStatusCategory.Solved, harness.Ticket("c-2").GetOrCreate<TicketPart>().StatusCategory);
    }

    [Fact]
    public async Task Standard_SkipsApproval()
    {
        // Arrange: a standard change made from a template, and one written by hand.
        var harness = new ChangeHarness();
        harness.AddPolicy("EveryChange", []);
        harness.AddTemplate("template-1");
        harness.AddChange("c-3", ChangeType.Standard, configure: part =>
        {
            part.TemplateId = "template-1";
            part.ImplementationPlan = "Restart the print spooler.";
        });
        harness.AddChange("c-4", ChangeType.Standard);

        // Act
        var fromTemplate = await harness.Changes.MoveAsync("c-3", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var byHand = await harness.Changes.MoveAsync("c-4", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(fromTemplate.Succeeded, string.Join(" ", fromTemplate.Errors));
        Assert.Equal(ChangeState.Scheduled, harness.Part("c-3").State);
        Assert.Equal(ChangeApprovalOutcome.None, harness.Part("c-3").ApprovalOutcome);
        Assert.Empty(harness.Approvals.Store.Entries);
        Assert.Equal(["A standard change is made from a standard change template."], byHand.Errors);
        Assert.Equal(ChangeState.Draft, harness.Part("c-4").State);
    }

    [Fact]
    public async Task Emergency_PostApproval()
    {
        // Arrange
        var harness = new ChangeHarness();
        harness.Approvals.Directory.People["team-ecab"] = ["kim"];
        harness.AddPolicy("EmergencyCab", [ChangeType.Emergency], "team-ecab");
        harness.AddChange("c-5", ChangeType.Emergency);

        // Act: submitted, it is implemented at once; it can't close before its approval is decided.
        var submitted = await harness.Changes.MoveAsync("c-5", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var stateAtOnce = harness.Part("c-5").State;
        await harness.Changes.MoveAsync("c-5", ChangeState.Implemented, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        await harness.Changes.MoveAsync("c-5", ChangeState.Review, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var earlyClose = await harness.Changes.MoveAsync("c-5", ChangeState.Closed, TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var request = await harness.Approvals.Manager.FindByIdAsync(harness.Part("c-5").ApprovalRequestId, TestContext.Current.CancellationToken);
        var approved = await harness.Approvals.Service.DecideAsync(request, TestSecurity.User("kim"), ApprovalDecisionKind.Approve, "Fine after the fact", TestContext.Current.CancellationToken);
        var close = await harness.Changes.MoveAsync("c-5", ChangeState.Closed, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal(ChangeState.Implementing, stateAtOnce);
        Assert.Equal(["An emergency change is closed once its approval after implementation is decided."], earlyClose.Errors);
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.True(close.Succeeded, string.Join(" ", close.Errors));
        Assert.Equal(ChangeState.Closed, harness.Part("c-5").State);
        Assert.Equal(ChangeApprovalOutcome.Approved, harness.Part("c-5").ApprovalOutcome);
        Assert.NotNull(harness.Part("c-5").ActualStartUtc);
        Assert.NotNull(harness.Part("c-5").ActualEndUtc);
    }

    [Fact]
    public void OverlapSameCi_Warns()
    {
        // Arrange: a change on the firewall from 10:00 to 12:00.
        var day = new DateTime(2026, 11, 16, 0, 0, 0, DateTimeKind.Utc);
        var change = new ChangeWindow("c-1", "T-1", day.AddHours(10), day.AddHours(12), ["firewall"]);
        var others = new[]
        {
            new ChangeWindow("c-2", "T-2", day.AddHours(11), day.AddHours(13), ["firewall", "switch"]),
            new ChangeWindow("c-3", "T-3", day.AddHours(11), day.AddHours(13), ["mail-server"]),
            new ChangeWindow("c-4", "T-4", day.AddHours(12), day.AddHours(14), ["firewall"]),
            new ChangeWindow("c-1", "T-1", day.AddHours(10), day.AddHours(12), ["firewall"]),
        };

        // Act
        var overlaps = ChangeOverlaps.Find(change, others);

        // Assert: only the crossing window on the same item; a window that starts as this one ends doesn't cross.
        var overlap = Assert.Single(overlaps);
        Assert.Equal("T-2", overlap.Other.Number);
        Assert.Equal(["firewall"], overlap.SharedAssetIds);
    }

    [Fact]
    public void Risk_IsScoredFromTheQuestionnaire()
    {
        // Arrange
        var settings = ChangeRiskSettings.CreateDefault();

        // Act
        var low = ChangeRiskCalculator.Calculate(settings, new Dictionary<string, string> { ["outage"] = "No", ["tested"] = "Yes" });
        var critical = ChangeRiskCalculator.Calculate(settings, new Dictionary<string, string> { ["outage"] = "Yes", ["tested"] = "No", ["backout"] = "No", ["reach"] = "Everyone" });

        // Assert
        Assert.Equal((0, ChangeRisk.Low), low);
        Assert.Equal((12, ChangeRisk.Critical), critical);
    }

    [Theory]
    [InlineData(ChangeState.Scheduled)]
    [InlineData(ChangeState.Implementing)]
    public async Task Normal_LeftInAssessment_CannotSkipTheCab(ChangeState target)
    {
        // Arrange: a normal change whose submission stopped in Assessment (the request threw, or the last save found the
        // ticket busy), so it has no approval request (review 4939673962).
        var harness = new ChangeHarness();
        harness.AddChange("c-6", ChangeType.Normal, configure: part => part.State = ChangeState.Assessment);

        // Act
        var moved = await harness.Changes.MoveAsync("c-6", target, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert: it waits for its CAB; it can only go back to draft and be submitted again.
        Assert.False(moved.Succeeded);
        Assert.Equal(ChangeState.Assessment, harness.Part("c-6").State);
        Assert.False(ChangeStateMachine.CanMoveByHand(harness.Part("c-6"), target));
        Assert.True(ChangeStateMachine.CanMoveByHand(harness.Part("c-6"), ChangeState.Draft));
    }

    [Fact]
    public async Task Normal_LeftInAssessment_GoesBackToDraft()
    {
        // Arrange
        var harness = new ChangeHarness();
        harness.AddChange("c-7", ChangeType.Normal, configure: part => part.State = ChangeState.Assessment);

        // Act
        var moved = await harness.Changes.MoveAsync("c-7", ChangeState.Draft, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(moved.Succeeded, string.Join(" ", moved.Errors));
        Assert.Equal(ChangeState.Draft, harness.Part("c-7").State);
    }

    [Fact]
    public async Task Normal_WithoutAWindow_IsNotSubmitted()
    {
        // Arrange: the window is approved with the plan and can't be set after, so a change that will be scheduled has it.
        var harness = new ChangeHarness();
        harness.AddPolicy("NormalCab", [ChangeType.Normal], "team-cab-1");
        harness.AddChange("c-8", ChangeType.Normal, configure: part => part.PlannedStartUtc = part.PlannedEndUtc = null);

        // Act
        var submitted = await harness.Changes.MoveAsync("c-8", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Set the change's planned start and end before submitting it."], submitted.Errors);
        Assert.Equal(ChangeState.Draft, harness.Part("c-8").State);
    }

    [Fact]
    public async Task Standard_WithItsPlanReplaced_IsNotScheduled()
    {
        // Arrange: a standard change made from a template whose plan was replaced while it was a draft (review 4939673958).
        var harness = new ChangeHarness();
        harness.AddTemplate("template-2", plan: "Restart the print spooler.");
        harness.AddChange("c-9", ChangeType.Standard, configure: part =>
        {
            part.TemplateId = "template-2";
            part.ImplementationPlan = "Replace the core switch.";
        });

        // Act
        var submitted = await harness.Changes.MoveAsync("c-9", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert: it skips approval only with the template's plan.
        Assert.False(submitted.Succeeded);
        Assert.Equal(ChangeState.Draft, harness.Part("c-9").State);
    }

    [Fact]
    public async Task Editor_AfterSubmission_KeepsWhatWasApproved()
    {
        // Arrange: a normal change the CAB approved.
        var harness = new ChangeHarness();
        harness.AddChange("c-10", ChangeType.Normal, answers: new() { ["outage"] = "No" }, configure: part =>
        {
            part.State = ChangeState.Approved;
            part.ImplementationPlan = "Patch the firewall.";
            part.BackoutPlan = "Restore the backup.";
        });
        var part = harness.Part("c-10");
        var posted = new ChangePartEditViewModel
        {
            Type = ChangeType.Normal,
            ImplementationPlan = "Replace the firewall.",
            BackoutPlan = "None.",
            PlannedStart = ChangeHarness.WindowStart.AddDays(3),
            PlannedEnd = ChangeHarness.WindowStart.AddDays(3).AddHours(8),
            Answers = new Dictionary<string, string> { ["outage"] = "Yes" },
        };

        // Act: the ticket's editor posts new plans, window and risk answers.
        await harness.Driver(TicketsChangesPermissions.ManageChanges).UpdateAsync(part, PartContext(posted));

        // Assert
        Assert.Equal("Patch the firewall.", part.ImplementationPlan);
        Assert.Equal("Restore the backup.", part.BackoutPlan);
        Assert.Equal(ChangeHarness.WindowStart, part.PlannedStartUtc);
        Assert.Equal(ChangeHarness.WindowStart.AddHours(2), part.PlannedEndUtc);
        Assert.Equal("No", part.RiskAnswers["outage"]);
    }

    [Fact]
    public async Task Editor_StandardFromTemplate_KeepsThePlan_TakesTheWindow()
    {
        // Arrange: a draft standard change made from a template.
        var harness = new ChangeHarness();
        harness.AddTemplate("template-3");
        harness.AddChange("c-11", ChangeType.Standard, configure: part =>
        {
            part.TemplateId = "template-3";
            part.ImplementationPlan = "Restart the print spooler.";
        });
        var part = harness.Part("c-11");
        var start = ChangeHarness.WindowStart.AddDays(1);
        var posted = new ChangePartEditViewModel
        {
            Type = ChangeType.Standard,
            ImplementationPlan = "Replace the core switch.",
            PlannedStart = start,
            PlannedEnd = start.AddHours(1),
        };

        // Act
        await harness.Driver().UpdateAsync(part, PartContext(posted));

        // Assert
        Assert.Equal("Restart the print spooler.", part.ImplementationPlan);
        Assert.Equal(start, part.PlannedStartUtc);
    }

    private static UpdatePartEditorContext PartContext(ChangePartEditViewModel posted)
        => new(
            new ContentTypePartDefinition(nameof(ChangePart), new ContentPartDefinition(nameof(ChangePart)), new System.Text.Json.Nodes.JsonObject()),
            PostedFormUpdateModel.CreateContext(posted));

    private sealed class ChangeHarness
    {
        public ChangeHarness()
        {
            Statuses.Entries.AddRange(
            [
                new TicketStatus { ItemId = "s-new", Name = "New", Category = TicketStatusCategory.New },
                new TicketStatus { ItemId = "s-open", Name = "Open", Category = TicketStatusCategory.Open },
                new TicketStatus { ItemId = "s-hold", Name = "On hold", Category = TicketStatusCategory.OnHold },
                new TicketStatus { ItemId = "s-solved", Name = "Solved", Category = TicketStatusCategory.Solved },
                new TicketStatus { ItemId = "s-closed", Name = "Closed", Category = TicketStatusCategory.Closed },
            ]);
            Tickets = new FakeTicketService(Statuses);

            Mock.Get(Approvals.PolicyManager)
                .Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Approvals.Policies.ToArray());

            var site = new SiteSettings();
            var siteService = new Mock<ISiteService>();

            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

            var clock = new Mock<IClock>();

            clock.SetupGet(entry => entry.UtcNow).Returns(new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc));

            var access = new Mock<ITicketAccessService>();

            access.Setup(service => service.CanAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<ContentItem>(), It.IsAny<TicketOperation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var services = new ServiceCollection();

            services.AddSingleton<ITicketService>(Tickets);
            services.AddSingleton(access.Object);
            services.AddSingleton(provider => new ChangeService(
                Tickets,
                Statuses,
                Approvals.Service,
                siteService.Object,
                Mock.Of<IContentManager>(),
                [],
                clock.Object,
                NullLogger<ChangeService>.Instance,
                RecipeRoundTrip.Localizer<ChangeService>()));

            var provider = services.BuildServiceProvider();

            Changes = provider.GetRequiredService<ChangeService>();
            Approvals.Types.Others[TicketsCmdbConstants.Changes.ApprovalType] = new ChangeApprovalTypeHandler(provider, RecipeRoundTrip.Localizer<ChangeApprovalTypeHandler>());
        }

        public ApprovalsTestContext Approvals { get; } = new();

        public InMemoryCatalog<TicketStatus> Statuses { get; } = new();

        public FakeTicketService Tickets { get; }

        public ChangeService Changes { get; }

        public void AddPolicy(string name, ChangeType[] types, params string[] teams)
        {
            var policy = new ApprovalPolicy
            {
                ItemId = "policy-" + name,
                Name = name,
                Title = name,
                Type = TicketsCmdbConstants.Changes.ApprovalType,
                Stages = [.. teams.Select(team => new ApprovalStage { Title = team, Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Team, Value = team }] })],
            };

            policy.Put(new ChangePolicyConditions { ChangeTypes = [.. types] });
            Approvals.Policies.Add(policy);
        }

        public void AddChange(string id, ChangeType type, Dictionary<string, string> answers = null, Action<ChangePart> configure = null)
        {
            var ticket = new ContentItem { ContentItemId = id, ContentType = "Change", DisplayText = "Firewall upgrade " + id, Latest = true };
            var part = new ChangePart { Type = type, RiskAnswers = answers ?? [], PlannedStartUtc = WindowStart, PlannedEndUtc = WindowStart.AddHours(2) };

            configure?.Invoke(part);
            ticket.Apply(new TicketPart { Number = "T-" + id, DeskId = "it", StatusId = "s-new", StatusCategory = TicketStatusCategory.New });
            ticket.Apply(part);
            Tickets.Items[id] = ticket;
        }

        public static DateTime WindowStart { get; } = new(2026, 11, 20, 22, 0, 0, DateTimeKind.Utc);

        // A standard change template with a plan, as Service Desk > Changes > Standard Changes keeps it.
        public void AddTemplate(string id, string plan = "Restart the print spooler.")
        {
            var ticket = new ContentItem { ContentItemId = id, ContentType = "Change", DisplayText = "Template " + id, Latest = true };

            ticket.Apply(new TicketPart { Number = "T-" + id, DeskId = "it", StatusId = "s-new", StatusCategory = TicketStatusCategory.New });
            ticket.Apply(new ChangePart { Type = ChangeType.Standard, IsTemplate = true, ImplementationPlan = plan, RiskAnswers = [] });
            Tickets.Items[id] = ticket;
        }

        public ChangePartDisplayDriver Driver(params global::OrchardCore.Security.Permissions.Permission[] grants)
            => new(
                Changes,
                overlaps: null,
                TestSecurity.Granting(grants),
                new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("riley") } },
                UtcLocalClock(),
                RecipeRoundTrip.Localizer<ChangePartDisplayDriver>());

        public ContentItem Ticket(string id)
            => Tickets.Items[id];

        // The site's time zone is UTC, so the editor's times are the stored ones.
        private static global::OrchardCore.Modules.ILocalClock UtcLocalClock()
        {
            var clock = new Mock<global::OrchardCore.Modules.ILocalClock>();
            clock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<global::OrchardCore.Modules.ITimeZone>(zone => zone.TimeZoneId == "UTC"));
            clock.Setup(value => value.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);

            return clock.Object;
        }

        public ChangePart Part(string id)
            => Tickets.Items[id].GetOrCreate<ChangePart>();
    }

    /// <summary>
    /// Tickets held in memory: edits and status moves change them in place.
    /// </summary>
    private sealed class FakeTicketService : ITicketService
    {
        private readonly InMemoryCatalog<TicketStatus> _statuses;

        public FakeTicketService(InMemoryCatalog<TicketStatus> statuses)
        {
            _statuses = statuses;
        }

        public Dictionary<string, ContentItem> Items { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, List<string>> StatusMoves { get; } = new(StringComparer.Ordinal);

        public Task<ContentItem> GetAsync(string ticketId)
            => Task.FromResult(Items.GetValueOrDefault(ticketId));

        public HashSet<string> OnceKeys { get; } = new(StringComparer.Ordinal);

        public Task<bool> TryMarkOnceAsync(string ticketId, string key, CancellationToken cancellationToken = default)
            => Task.FromResult(OnceKeys.Add(ticketId + "|" + key));

        public async Task<TicketResult> EditAsync(string ticketId, Func<ContentItem, Task<bool>> edit, TicketActor actor = null, CancellationToken cancellationToken = default)
        {
            if (!Items.TryGetValue(ticketId, out var item))
            {
                return new TicketResult { Errors = ["Not found."] };
            }

            return await edit(item) ? new TicketResult { Ticket = item } : new TicketResult { Ticket = item, Errors = ["Refused."] };
        }

        public Task<TicketResult> UpdateAsync(string ticketId, TicketUpdate update, TicketActor actor = null, CancellationToken cancellationToken = default)
        {
            var item = Items[ticketId];
            var status = _statuses.Entries.Single(entry => entry.ItemId == update.StatusId);

            item.Alter<TicketPart>(part =>
            {
                part.StatusId = status.ItemId;
                part.StatusCategory = status.Category;
            });

            if (!StatusMoves.TryGetValue(ticketId, out var moves))
            {
                StatusMoves[ticketId] = moves = [];
            }

            moves.Add(status.Category.ToString());

            return Task.FromResult(new TicketResult { Ticket = item });
        }

        public Task<TicketResult> CreateAsync(TicketCreateRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ContentItem> FindByNumberAsync(string number) => throw new NotSupportedException();

        public Task<TicketResult> ReplyAsync(string ticketId, TicketReply reply, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> AutoAssignAsync(string ticketId, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> MergeAsync(string ticketId, string intoTicketId, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> LinkAsync(string ticketId, global::CrestApps.OrchardCore.Records.RecordRef record, string kind, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> DeleteAsync(string ticketId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<(IReadOnlyList<ContentItem> Tickets, int Total)> ListAsync(TicketScopedQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> RateAsync(string ticketId, int score, string comment, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> RecordRatingRequestAsync(string ticketId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> StartApprovalAsync(string ticketId, IReadOnlyList<TicketApprovalStep> steps, string waitingStatusId = null, TicketActor actor = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> DecideApprovalAsync(string ticketId, string approverId, string approverName, bool approve, string comment, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TicketResult> CancelApprovalAsync(string ticketId, string reason, TicketActor actor, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
