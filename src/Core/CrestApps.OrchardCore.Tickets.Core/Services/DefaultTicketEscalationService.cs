using CrestApps.Core.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Runs the escalation chains of a ticket's desk. A step runs once per timer: the ticket keeps its key
/// (<c>escalation:{timer}:{chain}:{step}</c>) through <see cref="ITicketService.TryMarkOnceAsync"/> before the step acts,
/// so a warning or breach told twice, or two nodes, never run it twice. Changes go through the ticket service, so the
/// ticket's own rules, timeline and observers apply.
/// </summary>
public sealed class DefaultTicketEscalationService : ITicketEscalationService
{
    // The most users of the roles a step tells, so a role of thousands can't flood the notifications.
    private const int MaxRoleUsers = 200;

    private readonly ICatalog<TicketEscalationChain> _chains;
    private readonly ITicketService _tickets;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly IEnumerable<ITicketEscalationObserver> _observers;
    private readonly ITicketEscalationNotifier _notifier;
    private readonly ITeamMembershipService _memberships;
    private readonly ITimelineService _timeline;
    private readonly UserManager<IUser> _users;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultTicketEscalationService"/> class.
    /// </summary>
    public DefaultTicketEscalationService(
        ICatalog<TicketEscalationChain> chains,
        ITicketService tickets,
        ICatalog<TicketPriority> priorities,
        IEnumerable<ITicketEscalationObserver> observers,
        ILogger<DefaultTicketEscalationService> logger,
        IStringLocalizer<DefaultTicketEscalationService> stringLocalizer,
        ITicketEscalationNotifier notifier = null,
        ITeamMembershipService memberships = null,
        ITimelineService timeline = null,
        UserManager<IUser> users = null)
    {
        _chains = chains;
        _tickets = tickets;
        _priorities = priorities;
        _observers = observers;
        _notifier = notifier;
        _memberships = memberships;
        _timeline = timeline;
        _users = users;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// The key a ticket keeps once a step ran for a timer.
    /// </summary>
    /// <param name="timerId">The timer.</param>
    /// <param name="chainId">The chain.</param>
    /// <param name="stepId">The step.</param>
    /// <returns>The key.</returns>
    public static string RunKey(string timerId, string chainId, string stepId)
        => $"escalation:{timerId}:{chainId}:{stepId}";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TicketEscalationStepRun>> RunAsync(string ticketId, string timerId, string metric, bool breached, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(ticketId) || string.IsNullOrEmpty(timerId) || await _tickets.GetAsync(ticketId) is not { } ticket || !ticket.TryGet<TicketPart>(out var part))
        {
            return [];
        }

        var trigger = breached ? TicketEscalationTrigger.Breach : TicketEscalationTrigger.Warning;
        var runs = new List<TicketEscalationStepRun>();

        foreach (var chain in (await _chains.GetAllAsync(cancellationToken)).Where(chain => chain.Enabled && chain.DeskId == part.DeskId).OrderBy(chain => chain.Name, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var step in chain.Steps ?? [])
            {
                if (step is null
                    || step.Trigger != trigger
                    || (!string.IsNullOrEmpty(step.Metric) && !string.Equals(step.Metric, metric, StringComparison.OrdinalIgnoreCase))
                    || !await _tickets.TryMarkOnceAsync(ticketId, RunKey(timerId, chain.ItemId, step.Id ?? step.Name), cancellationToken))
                {
                    continue;
                }

                runs.Add(await RunStepAsync(chain, step, ticketId, timerId, metric, trigger, cancellationToken));
            }
        }

        if (runs.Count > 0 && await _tickets.GetAsync(ticketId) is { } saved)
        {
            foreach (var observer in _observers)
            {
                foreach (var run in runs)
                {
                    try
                    {
                        await observer.StepRunAsync(saved, run, cancellationToken);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        _logger.LogError(exception, "A ticket escalation observer failed.");
                    }
                }
            }
        }

        return runs;
    }

    private async Task<TicketEscalationStepRun> RunStepAsync(TicketEscalationChain chain, TicketEscalationStep step, string ticketId, string timerId, string metric, TicketEscalationTrigger trigger, CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var stepName = string.IsNullOrWhiteSpace(step.Name) ? chain.Name : step.Name;
        var actor = new TicketActor { Name = S["Escalation: {0}", stepName] };
        var update = new TicketUpdate { Reason = S["Escalation step {0} of {1}.", stepName, chain.Name] };
        var changes = false;

        if (!string.IsNullOrEmpty(step.ReassignTeamId))
        {
            // Moved to the team's queue, for that team to take.
            update.TeamId = step.ReassignTeamId;
            update.AssigneeId = string.Empty;
            changes = true;
        }

        if (step.RaisePriority && await HigherPriorityAsync(ticketId, cancellationToken) is { } higher)
        {
            update.PriorityId = higher;
            changes = true;
        }

        if (step.RaiseLevel)
        {
            update.RaiseEscalation = true;
            changes = true;
        }

        if (changes)
        {
            var updated = await _tickets.UpdateAsync(ticketId, update, actor, cancellationToken);

            errors.AddRange(updated.Errors);
        }

        var ticket = await _tickets.GetAsync(ticketId);
        var recipients = ticket is null ? [] : await RecipientsAsync(step, ticket, cancellationToken);
        var notified = new List<string>();

        if (recipients.Count > 0 && _notifier is not null)
        {
            await _notifier.NotifyAsync(ticket, step, recipients, trigger == TicketEscalationTrigger.Breach, metric, cancellationToken);
            notified.AddRange(recipients);
        }

        // The ticket's history says the step ran, also when it only told people.
        if (!changes && _timeline is not null)
        {
            await _timeline.AddAsync(new TimelineEntry
            {
                Subject = DefaultTicketService.SubjectOf(ticketId),
                Kind = TicketsConstants.EntryKinds.Event,
                Visibility = TimelineVisibility.Internal,
                Body = S["Escalation step {0} of {1} ran: {2} people were told.", stepName, chain.Name, notified.Count],
            }, cancellationToken);
        }

        return new TicketEscalationStepRun(chain.ItemId, step.Id, stepName, ticketId, timerId, metric, trigger, notified, errors);
    }

    // The next priority up from the ticket's, by rank; none when it has the highest.
    private async Task<string> HigherPriorityAsync(string ticketId, CancellationToken cancellationToken)
    {
        var rank = (await _tickets.GetAsync(ticketId))?.GetOrCreate<TicketPart>().PriorityRank ?? int.MaxValue;

        return (await _priorities.GetAllAsync(cancellationToken))
            .Where(priority => priority.Rank > rank)
            .OrderBy(priority => priority.Rank)
            .FirstOrDefault()?.ItemId;
    }

    private async Task<List<string>> RecipientsAsync(TicketEscalationStep step, ContentItem ticket, CancellationToken cancellationToken)
    {
        var part = ticket.GetOrCreate<TicketPart>();
        var recipients = new HashSet<string>(step.NotifyUserIds?.Where(id => !string.IsNullOrWhiteSpace(id)) ?? [], StringComparer.Ordinal);

        if (step.NotifyTeamLead && !string.IsNullOrEmpty(part.TeamId) && _memberships is not null)
        {
            foreach (var member in await _memberships.GetMembersAsync(part.TeamId, includeSubTeams: false, cancellationToken: cancellationToken))
            {
                if (member.Role is TeamMemberRoles.Lead or TeamMemberRoles.Manager && !string.IsNullOrEmpty(member.UserId))
                {
                    recipients.Add(member.UserId);
                }
            }
        }

        if (step.NotifyRoles is { Count: > 0 } roles && _users is not null)
        {
            foreach (var role in roles.Where(role => !string.IsNullOrWhiteSpace(role)))
            {
                foreach (var user in (await _users.GetUsersInRoleAsync(role)).Take(MaxRoleUsers))
                {
                    recipients.Add(await _users.GetUserIdAsync(user));
                }
            }
        }

        return [.. recipients];
    }
}
