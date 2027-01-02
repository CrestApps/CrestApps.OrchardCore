using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// An agent at work. They see what their screen shows, take a while over it, and act through the services their page uses.
/// </summary>
public sealed class SimulatedAgent
{
    private static readonly TimeSpan _heartbeat = TimeSpan.FromSeconds(30);

    private readonly CallWorld _world;
    private readonly AgentPlan _plan;
    private readonly HashSet<string> _seenOffers = new(StringComparer.Ordinal);
    private int _connections;
    private DateTime? _writesUpUntilUtc;
    private AgentAction? _nextOffer;

    internal SimulatedAgent(CallWorld world, AgentPlan plan)
    {
        _world = world;
        _plan = plan;
        Phone.AnswersAfter = TimeSpan.FromMilliseconds(plan.PhoneAnswersMs);
    }

    /// <summary>
    /// Gets which agent it is.
    /// </summary>
    public int Number => _plan.Number;

    /// <summary>
    /// Gets the agent's id.
    /// </summary>
    public string Id => SimulatedContactCenter.GetAgentId(_plan.Number);

    /// <summary>
    /// Gets the agent's user id.
    /// </summary>
    public string UserId => SimulatedContactCenter.GetUserId(_plan.Number);

    /// <summary>
    /// Gets a value indicating whether the agent's page is open.
    /// </summary>
    public bool IsOnline { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the agent means to take calls.
    /// </summary>
    public bool IsSignedIn { get; private set; }

    private AgentPhone Phone => _world.Carrier.GetPhone(UserId);

    private string ConnectionId => $"{UserId}-{_connections}";

    /// <summary>
    /// Opens the page and signs in.
    /// </summary>
    public async Task SignInAsync()
    {
        await OpenPageAsync();
        IsSignedIn = true;
        await _world.Site.InScopeAsync(services => services.GetRequiredService<IAgentPresenceManager>()
            .SignInAsync(UserId, [SimulatedContactCenter.QueueId], [SimulatedContactCenter.CampaignId]));
    }

    /// <summary>
    /// Does something of their own accord.
    /// </summary>
    /// <param name="operation">What.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task DoAsync(CallOperation operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        switch (operation.Action)
        {
            case AgentAction.TakesBreak:
                await SetPresenceAsync(AgentPresenceStatus.Break);

                break;

            case AgentAction.ComesBack:
                await SetPresenceAsync(AgentPresenceStatus.Available);

                break;

            case AgentAction.SignsOut:
                IsSignedIn = false;
                await _world.Site.InScopeAsync(services => services.GetRequiredService<IAgentPresenceManager>().SignOutAsync(UserId));

                break;

            case AgentAction.SignsIn:
                await SignInAsync();

                break;

            case AgentAction.ClosesLaptop:
                // Nothing tells the server: the connection is simply gone.
                IsOnline = false;
                Phone.IsOnline = false;
                DropPhoneLegs();

                break;

            case AgentAction.OpensLaptop:
                await OpenPageAsync();

                if (IsSignedIn)
                {
                    await SignInAsync();
                }

                break;

            case AgentAction.ReloadsPage:
                DropPhoneLegs();
                var left = ConnectionId;
                await OpenPageAsync();
                await _world.Site.InScopeAsync(services => services.GetRequiredService<IAgentSessionService>().DisconnectAsync(UserId, left, cancellationToken));

                break;

            case AgentAction.HangsUp:
                DropPhoneLegs();

                break;

            case AgentAction.IgnoresNextOffer or AgentAction.DeclinesNextOffer or AgentAction.DoubleClicksNextOffer:
                _nextOffer = operation.Action;

                break;
        }
    }

    /// <summary>
    /// Looks at the screen.
    /// </summary>
    /// <param name="profile">What the site says about the agent.</param>
    /// <param name="offers">The offers on the screen.</param>
    /// <param name="now">The moment it is.</param>
    internal void Look(AgentProfile profile, IEnumerable<ActivityReservation> offers, DateTime now)
    {
        foreach (var offer in offers)
        {
            if (_seenOffers.Add(offer.ItemId) && IsOnline)
            {
                TakeOffer(offer);
            }
        }

        if (profile.PresenceStatus != AgentPresenceStatus.WrapUp)
        {
            _writesUpUntilUtc = null;
        }
        else if (_writesUpUntilUtc is null && _plan.WrapUpMs >= 0)
        {
            _writesUpUntilUtc = now.AddMilliseconds(_plan.WrapUpMs);
            _world.Schedule(TimeSpan.FromMilliseconds(_plan.WrapUpMs), $"{Id} completes", CompleteAsync);
        }
    }

    private void TakeOffer(ActivityReservation offer)
    {
        var choice = _nextOffer;
        _nextOffer = null;

        if (choice == AgentAction.IgnoresNextOffer)
        {
            return;
        }

        _world.Schedule(TimeSpan.FromMilliseconds(_plan.ClicksAfterMs), $"{Id} {(choice == AgentAction.DeclinesNextOffer ? "declines" : "accepts")}", async cancellationToken =>
        {
            if (!IsOnline)
            {
                return;
            }

            if (choice == AgentAction.DeclinesNextOffer)
            {
                await _world.Site.InScopeAsync(services => services.GetRequiredService<IContactCenterCallCommandService>().DeclineInboundOfferAsync(offer.ItemId, UserId, cancellationToken));

                return;
            }

            await AcceptAsync(offer, cancellationToken);

            if (choice == AgentAction.DoubleClicksNextOffer)
            {
                await AcceptAsync(offer, cancellationToken);
            }
        });
    }

    private async Task AcceptAsync(ActivityReservation offer, CancellationToken cancellationToken)
    {
        // The leg that was rung ahead of the click is picked up by the same click.
        var leg = _world.Carrier.Legs.LastOrDefault(item => item.IsLive && item.ReservationId == offer.ItemId && item.Party == UserId);

        if (leg is not null)
        {
            await _world.Carrier.PickUpAsync(leg);
        }

        var result = await _world.Site.InScopeAsync(services => services.GetRequiredService<IContactCenterCallCommandService>().AcceptInboundOfferAsync(offer.ItemId, UserId, cancellationToken));
        _world.Trace.Add(_world.Now, "accept", $"{Id} {(result.Succeeded ? "ok" : result.Reason)}");
    }

    private async Task CompleteAsync(CancellationToken cancellationToken)
    {
        if (!IsOnline)
        {
            return;
        }

        await _world.Site.InScopeAsync(async services =>
        {
            var waiting = await services.GetRequiredService<IInteractionManager>().GetPendingWrapUpsByAgentAsync(Id, cancellationToken);
            var activities = services.GetRequiredService<IOmnichannelActivityManager>();

            foreach (var interaction in waiting)
            {
                if (await activities.FindByIdAsync(interaction.ActivityItemId, cancellationToken) is not { } activity)
                {
                    continue;
                }

                activity.DispositionId = SimulatedContactCenter.DispositionId;

                var result = await services.GetRequiredService<IActivityDispositionService>().ApplyAsync(new ActivityDispositionRequest
                {
                    Activity = activity,
                    DispositionId = SimulatedContactCenter.DispositionId,
                    Source = ActivityDispositionSource.Agent,
                    ActorId = UserId,
                    ActorDisplayName = UserId,
                }, cancellationToken);

                _world.Trace.Add(_world.Now, "completed", $"{Id} {(result.Succeeded ? "ok" : result.ErrorMessage)}");
            }
        });
    }

    private async Task OpenPageAsync()
    {
        IsOnline = true;
        Phone.IsOnline = true;
        _connections++;
        await _world.Site.InScopeAsync(services => services.GetRequiredService<IAgentSessionService>().ConnectAsync(UserId, ConnectionId, UserId, UserId));
        ScheduleHeartbeat(_connections);
    }

    private void ScheduleHeartbeat(int connection)
        => _world.Schedule(_heartbeat, "heartbeat", async cancellationToken =>
        {
            if (!IsOnline || connection != _connections)
            {
                return;
            }

            await _world.Site.InScopeAsync(services => services.GetRequiredService<IAgentSessionService>().HeartbeatAsync(UserId, ConnectionId, cancellationToken));
            ScheduleHeartbeat(connection);
        });

    private Task SetPresenceAsync(AgentPresenceStatus status)
        => _world.Site.InScopeAsync(services => services.GetRequiredService<IAgentPresenceManager>().SetPresenceAsync(UserId, status, reason: null));

    private void DropPhoneLegs()
    {
        foreach (var leg in _world.Carrier.Legs.Where(item => item.IsLive && item.Kind == LegKind.Agent && item.Party == UserId).ToArray())
        {
            _world.Carrier.HangUpByParty(leg);
        }
    }
}
