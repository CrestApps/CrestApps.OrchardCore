using CrestApps.Core.Services;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Escalation chains (WP04-T04): a step runs once per service-level timer, tells the team lead, and moves the ticket
/// through the ticket service.
/// </summary>
public sealed class TicketEscalationTests
{
    private const string DeskTeam = "4tkteamdesk000000000000000";
    private const string TierTwo = "4tkteamtier2000000000000000";

    [Fact]
    public async Task Breach_RunsStepOnce()
    {
        // Arrange
        var chains = Chains(new TicketEscalationStep { Id = "raise", Name = "Raise", Trigger = TicketEscalationTrigger.Breach, Metric = ServiceLevelMetrics.Resolution, RaiseLevel = true });
        await using var kit = await CreateKitAsync(chains);
        var ticketId = await CreateTicketAsync(kit);

        // Act
        var first = await RunAsync(kit, ticketId, "timer-1", breached: true);
        var again = await RunAsync(kit, ticketId, "timer-1", breached: true);
        var warning = await RunAsync(kit, ticketId, "timer-1", breached: false);
        var otherMetric = await RunAsync(kit, ticketId, "timer-2", breached: true, metric: ServiceLevelMetrics.FirstResponse);
        var ticket = await kit.GetAsync(ticketId);

        // Assert: once for the timer, never for a warning or another metric.
        Assert.Equal("Raise", Assert.Single(first).StepName);
        Assert.Empty(again);
        Assert.Empty(warning);
        Assert.Empty(otherMetric);
        Assert.Equal(1, ticket.GetOrCreate<TicketPart>().EscalationLevel);
    }

    [Fact]
    public async Task Warning_NotifiesTeamLead()
    {
        // Arrange
        var chains = Chains(new TicketEscalationStep { Id = "lead", Name = "Tell the lead", Trigger = TicketEscalationTrigger.Warning, NotifyTeamLead = true, NotifyUserIds = ["u-duty"] });
        var notifier = new RecordingNotifier();
        await using var kit = await CreateKitAsync(chains, notifier);
        var ticketId = await CreateTicketAsync(kit);

        // Act
        var runs = await RunAsync(kit, ticketId, "timer-1", breached: false);

        // Assert: the lead (not the plain member) and the named user were told, about the warning.
        var told = Assert.Single(notifier.Calls);
        Assert.Equal(["u-duty", "u-lead"], told.UserIds.Order(StringComparer.Ordinal));
        Assert.False(told.Breached);
        Assert.Equal(["u-duty", "u-lead"], Assert.Single(runs).NotifiedUserIds.Order(StringComparer.Ordinal));
        Assert.Contains(await kit.EntriesAsync(ticketId), entry => entry.Kind == TicketsConstants.EntryKinds.Event && entry.Body.Contains("Tell the lead", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reassign_UsesTicketService()
    {
        // Arrange
        var chains = Chains(new TicketEscalationStep { Id = "tier2", Name = "To tier 2", Trigger = TicketEscalationTrigger.Breach, ReassignTeamId = TierTwo, RaisePriority = true });
        await using var kit = await CreateKitAsync(chains);
        var ticketId = await CreateTicketAsync(kit);
        kit.Observers.Events.Clear();

        // Act
        var runs = await RunAsync(kit, ticketId, "timer-1", breached: true);
        var ticket = await kit.GetAsync(ticketId);
        var part = ticket.GetOrCreate<TicketPart>();

        // Assert: moved to the team, unassigned, one priority up, as a change the ticket service made and told of.
        Assert.Empty(Assert.Single(runs).Errors);
        Assert.Equal(TierTwo, part.TeamId);
        Assert.Null(part.AssigneeId);
        Assert.Equal(TicketKit.Urgent.ItemId, part.PriorityId);
        Assert.Contains(kit.Observers.Events, name => name.StartsWith("Updated", StringComparison.Ordinal));
        Assert.Contains(await kit.EntriesAsync(ticketId), entry => entry.Body?.Contains("To tier 2", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Observer_RunsTheTicketsChain_OnlyForTicketTimers()
    {
        // Arrange
        var chains = Chains(new TicketEscalationStep { Id = "raise", Trigger = TicketEscalationTrigger.Breach, RaiseLevel = true });
        await using var kit = await CreateKitAsync(chains);
        var ticketId = await CreateTicketAsync(kit);

        // Act
        await kit.RunAsync(async services =>
        {
            var observer = new TicketEscalationServiceLevelObserver(new Lazy<ITicketEscalationService>(services.GetRequiredService<ITicketEscalationService>));
            await observer.BreachedAsync(new ServiceLevelTimer { ItemId = "t-1", Subject = new("WorkOrder", ticketId), Metric = ServiceLevelMetrics.Resolution }, TestContext.Current.CancellationToken);
            await observer.BreachedAsync(new ServiceLevelTimer { ItemId = "t-2", Subject = new(TicketsConstants.RecordKind, ticketId), Metric = ServiceLevelMetrics.Resolution }, TestContext.Current.CancellationToken);

            return true;
        });
        var ticket = await kit.GetAsync(ticketId);

        // Assert
        Assert.Equal(1, ticket.GetOrCreate<TicketPart>().EscalationLevel);
    }

    private static InMemoryCatalog<TicketEscalationChain> Chains(params TicketEscalationStep[] steps)
    {
        var chains = new InMemoryCatalog<TicketEscalationChain>();
        chains.Entries.Add(new TicketEscalationChain { ItemId = "chain", Name = "Support escalations", DeskId = "support", Steps = [.. steps] });

        return chains;
    }

    private static Task<IReadOnlyList<TicketEscalationStepRun>> RunAsync(TicketKit kit, string ticketId, string timerId, bool breached, string metric = ServiceLevelMetrics.Resolution)
        => kit.RunAsync(services => services.GetRequiredService<ITicketEscalationService>().RunAsync(ticketId, timerId, metric, breached, TestContext.Current.CancellationToken));

    private static async Task<string> CreateTicketAsync(TicketKit kit)
    {
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Subject = "The mail server is down",
            Body = "Nobody can send mail.",
            DeskId = "support",
            TeamId = DeskTeam,
            AssigneeId = "u-agent",
            Channel = TicketsConstants.Channels.Agent,
        }, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, string.Join("; ", result.Errors));

        return result.Ticket.ContentItemId;
    }

    private static Task<TicketKit> CreateKitAsync(InMemoryCatalog<TicketEscalationChain> chains, RecordingNotifier notifier = null)
    {
        var memberships = new Mock<ITeamMembershipService>();
        memberships.Setup(value => value.GetMembersAsync(DeskTeam, It.IsAny<bool>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new TeamMember { TeamId = DeskTeam, UserId = "u-lead", Role = TeamMemberRoles.Lead },
                new TeamMember { TeamId = DeskTeam, UserId = "u-agent", Role = TeamMemberRoles.Member },
            ]);

        return TicketKit.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<ICatalog<TicketEscalationChain>>(chains);
            services.AddSingleton(memberships.Object);
            services.AddScoped<ITicketEscalationService, DefaultTicketEscalationService>();

            if (notifier is not null)
            {
                services.AddSingleton<ITicketEscalationNotifier>(notifier);
            }
        });
    }

    private sealed class RecordingNotifier : ITicketEscalationNotifier
    {
        public List<(IReadOnlyCollection<string> UserIds, bool Breached)> Calls { get; } = [];

        public Task<int> NotifyAsync(ContentItem ticket, TicketEscalationStep step, IReadOnlyCollection<string> userIds, bool breached, string metric, CancellationToken cancellationToken = default)
        {
            Calls.Add((userIds, breached));

            return Task.FromResult(userIds.Count);
        }
    }
}
