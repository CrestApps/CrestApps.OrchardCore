using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Core.Api;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Writes tickets and their timeline for a model: names next to the ids, so an answer can name a desk or a person instead
/// of guessing from an id, and every time in the user's time zone. It reads the desks, statuses and priorities once for
/// all the tickets of an answer.
/// </summary>
internal sealed class TicketDescriber
{
    private const string UtcSuffix = "Utc";

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, string> _desks;
    private readonly Dictionary<string, string> _statuses;
    private readonly Dictionary<string, string> _priorities;
    private readonly Dictionary<string, string> _teams = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _people = new(StringComparer.Ordinal);
    private readonly ITeamManager _teamManager;
    private readonly IPartyDirectory _parties;
    private readonly ILocalClock _localClock;
    private readonly DateTime _now;

    private TicketDescriber(
        IServiceProvider services,
        IEnumerable<TicketDesk> desks,
        IEnumerable<TicketStatus> statuses,
        IEnumerable<TicketPriority> priorities)
    {
        _desks = desks.ToDictionary(desk => desk.ItemId, desk => desk.Name, StringComparer.Ordinal);
        _statuses = statuses.ToDictionary(status => status.ItemId, status => status.Name, StringComparer.Ordinal);
        _priorities = priorities.ToDictionary(priority => priority.ItemId, priority => priority.Name, StringComparer.Ordinal);
        _teamManager = services.GetService<ITeamManager>();
        _parties = services.GetService<IPartyDirectory>();
        _localClock = services.GetRequiredService<ILocalClock>();
        _now = services.GetRequiredService<IClock>().UtcNow;
    }

    /// <summary>
    /// Creates a describer with the names it needs.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The describer.</returns>
    public static async Task<TicketDescriber> CreateAsync(IServiceProvider services, CancellationToken cancellationToken)
        => new(
            services,
            await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken),
            await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(cancellationToken),
            await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync(cancellationToken));

    /// <summary>
    /// Describes a ticket.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its values.</returns>
    public async Task<JsonObject> DescribeAsync(ContentItem ticket, CancellationToken cancellationToken)
    {
        var model = TicketApiModel.From(ticket);
        var node = await ToLocalTimesAsync(JsonSerializer.SerializeToNode(model, _jsonOptions).AsObject());

        node["desk"] = NameOf(_desks, model.DeskId);
        node["status"] = NameOf(_statuses, model.StatusId);
        node["priority"] = NameOf(_priorities, model.PriorityId);
        node["team"] = await TeamNameAsync(model.TeamId, cancellationToken);
        node["assignee"] = await PersonNameAsync(model.AssigneeId, cancellationToken);
        node["overdue"] = model.NextDueUtc is { } due && due <= _now;

        return node;
    }

    /// <summary>
    /// Describes a reply, a note or an event of a ticket.
    /// </summary>
    /// <param name="entry">The timeline entry.</param>
    /// <returns>Its values.</returns>
    public Task<JsonObject> DescribeAsync(TimelineEntry entry)
        => ToLocalTimesAsync(JsonSerializer.SerializeToNode(TicketApiEntry.From(entry, [], null), _jsonOptions).AsObject());

    /// <summary>
    /// Writes a stored time in the user's time zone.
    /// </summary>
    /// <param name="utc">The time in UTC.</param>
    /// <returns>The local time with its offset, or <see langword="null"/>.</returns>
    public Task<string> ToLocalAsync(DateTime? utc)
        => AIModuleTools.ToLocalAsync(_localClock, utc);

    // "nextDueUtc" becomes "nextDue", in the user's time zone.
    private async Task<JsonObject> ToLocalTimesAsync(JsonObject values)
    {
        foreach (var (name, value) in values.ToArray())
        {
            if (!name.EndsWith(UtcSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            values.Remove(name);
            values[name.Substring(0, name.Length - UtcSuffix.Length)] = await ToLocalAsync(value?.GetValue<DateTime>());
        }

        return values;
    }

    private async Task<string> TeamNameAsync(string teamId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(teamId) || _teamManager is null)
        {
            return null;
        }

        if (!_teams.TryGetValue(teamId, out var name))
        {
            name = (await _teamManager.FindByIdAsync(teamId, cancellationToken))?.Name;
            _teams[teamId] = name;
        }

        return name;
    }

    private async Task<string> PersonNameAsync(string userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(userId) || _parties is null)
        {
            return null;
        }

        if (!_people.TryGetValue(userId, out var name))
        {
            name = await _parties.GetNameAsync(new PartyRef(PartyKinds.User, userId), cancellationToken);
            _people[userId] = name;
        }

        return name;
    }

    private static string NameOf(Dictionary<string, string> names, string id)
        => id is not null && names.TryGetValue(id, out var name) ? name : null;
}
