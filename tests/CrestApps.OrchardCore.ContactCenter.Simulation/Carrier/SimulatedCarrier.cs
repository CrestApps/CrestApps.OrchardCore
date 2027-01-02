using System.Globalization;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The telephone network and the carrier's side of every call. It knows nothing about the application: it takes requests,
/// lets people ring, answer and hang up as their plan says, and sends messages about it. It reaches nobody.
/// </summary>
public sealed partial class SimulatedCarrier
{
    /// <summary>
    /// How long a phone rings when the application sets no limit.
    /// </summary>
    public static readonly TimeSpan LongestRing = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan _agentStaysFor = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _verdictAfter = TimeSpan.FromMilliseconds(1_800);
    private static readonly TimeSpan _machineRecordsFor = TimeSpan.FromSeconds(45);

    private readonly SimulationQueue _queue;
    private readonly FaultInjector _faults;
    private readonly SimulationRandom _random;
    private readonly SimulationTrace _trace;
    private readonly Dictionary<string, SimulatedLeg> _legs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AgentPhone> _phones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SimulatedLeg> _byCommand = new(StringComparer.Ordinal);
    private readonly List<SimulatedLeg> _ordered = [];
    private readonly List<CarrierNotice> _notices = [];
    private DateTimeOffset _outageUntil;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulatedCarrier"/> class.
    /// </summary>
    /// <param name="queue">What is going to happen.</param>
    /// <param name="faults">What goes wrong.</param>
    /// <param name="random">Where delays come from.</param>
    /// <param name="trace">What happened.</param>
    public SimulatedCarrier(SimulationQueue queue, FaultInjector faults, SimulationRandom random, SimulationTrace trace)
    {
        _queue = queue;
        _faults = faults;
        _random = random;
        _trace = trace;
    }

    /// <summary>
    /// Gets or sets what receives the carrier's messages.
    /// </summary>
    public Func<CarrierNotice, CancellationToken, Task> Deliver { get; set; }

    /// <summary>
    /// Gets or sets what a person does when called, by number.
    /// </summary>
    public Func<string, CustomerPlan> GetPlan { get; set; } = _ => new CustomerPlan(CustomerAnswer.Person, 4_000, 30_000, 20_000);

    /// <summary>
    /// Gets every leg there was, in order.
    /// </summary>
    public IReadOnlyList<SimulatedLeg> Legs => _ordered;

    /// <summary>
    /// Gets every message about a leg, in the order things happened. A message a fault lost is in it too.
    /// </summary>
    public IReadOnlyList<CarrierNotice> Notices => _notices;

    /// <summary>
    /// Gets a value indicating whether the carrier can be reached.
    /// </summary>
    public bool IsReachable => _queue.Clock.GetUtcNow() >= _outageUntil;

    private DateTime UtcNow => _queue.Clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Gets an agent's soft phone.
    /// </summary>
    /// <param name="userId">The agent's user id.</param>
    /// <returns>The phone.</returns>
    public AgentPhone GetPhone(string userId)
    {
        if (!_phones.TryGetValue(userId, out var phone))
        {
            _phones[userId] = phone = new AgentPhone();
        }

        return phone;
    }

    /// <summary>
    /// Finds a leg.
    /// </summary>
    /// <param name="id">The leg's id.</param>
    /// <returns>The leg, or <see langword="null"/>.</returns>
    public SimulatedLeg Find(string id)
        => id is null ? null : _legs.GetValueOrDefault(id);

    /// <summary>
    /// Finds the leg a command placed.
    /// </summary>
    /// <param name="commandId">The command's id.</param>
    /// <returns>The leg, or <see langword="null"/>.</returns>
    public SimulatedLeg FindByCommand(string commandId)
        => commandId is null ? null : _byCommand.GetValueOrDefault(commandId);

    /// <summary>
    /// Cuts the carrier off: requests fail, and messages wait until it is back.
    /// </summary>
    /// <param name="duration">For how long.</param>
    public void StartOutage(TimeSpan duration)
    {
        _outageUntil = _queue.Clock.GetUtcNow() + duration;
        Trace("outage", duration.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
    }

    /// <summary>
    /// Calls a person.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The leg.</returns>
    public async Task<SimulatedLeg> DialAsync(CarrierDial call, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (call.CommandId is not null && _byCommand.TryGetValue(call.CommandId, out var same))
        {
            return same;
        }

        SimulatedLeg leg = null;

        await CommandAsync("dial", () =>
        {
            leg = Add(call.Kind, call.Number, call.From, GetPlan(call.Number), call);

            if (call.CommandId is not null)
            {
                _byCommand[call.CommandId] = leg;
            }
        }, () => RingOutAsync(leg, call, cancellationToken), () => leg.IsUnheard = true);

        return leg;
    }

    private async Task RingOutAsync(SimulatedLeg leg, CarrierDial call, CancellationToken cancellationToken)
    {
        await NotifyAsync(leg, LegState.Initiated, cancellationToken);
        var limit = call.RingLimit ?? LongestRing;
        var rings = TimeSpan.FromMilliseconds(leg.Plan.RingMs);

        Later(TimeSpan.FromMilliseconds(600), leg, LegState.Initiated, "ring", () => RingAsync(leg));

        if (leg.Plan.Answer == CustomerAnswer.Nobody || rings > limit)
        {
            Later(limit, leg, "unanswered", () => EndAsync(leg, HangupCause.NoAnswer, byParty: true));

            return;
        }

        Later(rings, leg, "picked-up", () => leg.Plan.Answer switch
        {
            CustomerAnswer.Busy => EndAsync(leg, HangupCause.Busy, byParty: true),
            CustomerAnswer.Declined => EndAsync(leg, HangupCause.Rejected, byParty: true),
            CustomerAnswer.NotInService => EndAsync(leg, HangupCause.NotInService, byParty: true),
            _ => PickUpAsync(leg),
        });
    }

    /// <summary>
    /// A person calls the site.
    /// </summary>
    /// <param name="number">The person's number.</param>
    /// <param name="called">The number that is called.</param>
    /// <param name="plan">What the person does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The leg.</returns>
    public async Task<SimulatedLeg> CallInAsync(string number, string called, CustomerPlan plan, CancellationToken cancellationToken = default)
    {
        var leg = Add(LegKind.Caller, number, called, plan, call: null);
        await NotifyAsync(leg, LegState.Initiated, cancellationToken);

        // Nobody answers a call for two minutes: the person gives up.
        Later(TimeSpan.FromMilliseconds(plan.PatienceMs), leg, LegState.Initiated, "gave-up", () => EndAsync(leg, HangupCause.Canceled, byParty: true));

        return leg;
    }

    /// <summary>
    /// Rings an agent's soft phone.
    /// </summary>
    /// <param name="userId">The agent's user id.</param>
    /// <param name="peerId">The leg the agent is rung for.</param>
    /// <param name="reservationId">The offer the agent is rung for, when it is rung ahead of the click.</param>
    /// <param name="answersByItself">Whether the phone answers without a click.</param>
    /// <param name="joinsOnAnswer">Whether the agent is joined to the peer as soon as the phone answers.</param>
    /// <param name="ringLimit">How long it may ring.</param>
    /// <param name="clientState">What the application wrote on the leg.</param>
    /// <param name="isKnown">Whether the phone is where the carrier was told to ring it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The leg.</returns>
    public async Task<SimulatedLeg> RingAgentAsync(
        string userId,
        string peerId,
        string reservationId,
        bool answersByItself,
        bool joinsOnAnswer,
        TimeSpan? ringLimit,
        string clientState = null,
        bool isKnown = true,
        CancellationToken cancellationToken = default)
    {
        SimulatedLeg leg = null;
        var phone = GetPhone(userId);

        await CommandAsync("ring-agent", () =>
        {
            leg = Register(new SimulatedLeg
            {
                Id = NextId(),
                Kind = LegKind.Agent,
                Party = userId,
                PeerId = peerId,
                ReservationId = reservationId,
                JoinsOnAnswer = joinsOnAnswer,
                ClientState = clientState,
                CreatedUtc = UtcNow,
            });
        }, () => RingPhoneAsync(leg, phone, isKnown, answersByItself, ringLimit ?? LongestRing, cancellationToken));

        return leg;
    }

    private async Task RingPhoneAsync(SimulatedLeg leg, AgentPhone phone, bool isKnown, bool answersByItself, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (!phone.IsOnline || !isKnown)
        {
            leg.IsUnreachable = true;
            Later(TimeSpan.FromMilliseconds(200), leg, "unreachable", () => EndAsync(leg, HangupCause.Rejected, byParty: true));

            return;
        }

        await NotifyAsync(leg, LegState.Initiated, cancellationToken);
        Later(TimeSpan.FromMilliseconds(250), leg, LegState.Initiated, "ring", () => RingAsync(leg));
        Later(limit, leg, "unanswered", () => leg.State == LegState.Answered
            ? Task.CompletedTask
            : EndAsync(leg, HangupCause.NoAnswer, byParty: true));

        if (answersByItself)
        {
            Later(phone.AnswersAfter, leg, "picked-up", () => PickUpAsync(leg));
        }
    }

    /// <summary>
    /// Answers the call of somebody who called in.
    /// </summary>
    /// <param name="legId">The leg.</param>
    public Task AnswerAsync(string legId)
        => CommandAsync("answer", () =>
        {
            var leg = GetLive(legId);

            if (leg.Kind != LegKind.Caller || leg.State == LegState.Answered)
            {
                throw new CarrierRefusedException("The call cannot be answered: it was placed from here or is answered already.");
            }

            Answered(leg);
            Soon(leg, LegState.Answered);
        });

    /// <summary>
    /// The agent's phone answers, by the agent's hand or by itself.
    /// </summary>
    /// <param name="leg">The leg.</param>
    public Task PickUpAsync(SimulatedLeg leg)
    {
        ArgumentNullException.ThrowIfNull(leg);

        if (!leg.IsLive || leg.State == LegState.Answered)
        {
            return Task.CompletedTask;
        }

        Answered(leg);

        if (leg.JoinsOnAnswer && Find(leg.PeerId) is { State: LegState.Answered } peer)
        {
            Join(leg, peer);
        }

        Soon(leg, LegState.Answered);

        if (leg.Kind is LegKind.Customer or LegKind.Transfer)
        {
            if (_faults.Pass(CarrierFaults.Line, "answer") is not null)
            {
                Later(TimeSpan.FromMilliseconds(300), leg, "hung-up", () => EndAsync(leg, HangupCause.NormalClearing, byParty: true));
            }

            if (leg.DetectsMachines)
            {
                Later(_verdictAfter, leg, "verdict", () =>
                {
                    GiveVerdict(leg);

                    return Task.CompletedTask;
                });
            }

            if (leg.Plan.Answer == CustomerAnswer.Machine)
            {
                Later(_machineRecordsFor, leg, "recorded", () => EndAsync(leg, HangupCause.NormalClearing, byParty: true));
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Joins two answered legs, so that they hear each other.
    /// </summary>
    /// <param name="first">A leg.</param>
    /// <param name="second">The other.</param>
    /// <param name="moves">Whether both leave whoever they are joined to first.</param>
    public Task JoinAsync(string first, string second, bool moves = false)
        => CommandAsync("join", () =>
        {
            var one = GetLive(first);
            var other = GetLive(second);

            if (one.State != LegState.Answered || other.State != LegState.Answered)
            {
                throw new CarrierRefusedException("The call is not answered yet.", CarrierRefusal.NotAnswered);
            }

            if (moves)
            {
                Part(one);
                Part(other);
            }

            Join(one, other);
        });

    /// <summary>
    /// Takes a leg out of whatever it is joined to, and keeps it.
    /// </summary>
    /// <param name="legId">The leg.</param>
    public Task ParkAsync(string legId)
        => CommandAsync("park", () => Part(GetLive(legId)));

    /// <summary>
    /// Hangs a leg up for the application. A leg that is over already is refused.
    /// </summary>
    /// <param name="legId">The leg.</param>
    public async Task HangUpAsync(string legId)
    {
        try
        {
            await CommandAsync("hangup", () => LetGo(legId));
        }
        catch (Exception exception) when (exception is CarrierUnreachableException or CarrierRefusedException && Find(legId) is { IsLive: true } leg)
        {
            leg.IsReleaseLost = true;

            throw;
        }
    }

    private void LetGo(string legId)
    {
        var leg = GetLive(legId);

        if (leg.State != LegState.Answered && _faults.Pass(CarrierFaults.Line, "cancel") is { } fault)
        {
            _queue.Schedule(CarrierFaults.GetDuration(fault), $"rings-on {leg.Id}", () => End(leg, HangupCause.Canceled, byParty: false));

            return;
        }

        End(leg, leg.State == LegState.Answered ? HangupCause.NormalClearing : HangupCause.Canceled, byParty: false);
    }

    /// <summary>
    /// Plays or says something on a leg.
    /// </summary>
    /// <param name="legId">The leg.</param>
    /// <param name="what">What.</param>
    public async Task PlayAsync(string legId, string what)
    {
        try
        {
            await CommandAsync("play", () =>
            {
                var leg = GetLive(legId);
                leg.Heard.Add(what);
                leg.Audio = what is "silence" or "resume" ? null : what;
                Trace("plays", $"{leg.Id} {what}");
            });
        }
        catch (Exception exception) when (exception is CarrierUnreachableException or CarrierRefusedException && Find(legId) is { IsLive: true } leg)
        {
            leg.IsAudioLost = true;

            throw;
        }
    }

    /// <summary>
    /// Sends a party on to another number. They hear it ring, and are joined to whoever answers. When nobody does, they stay
    /// on the line, and the sender is told only if it marked the call.
    /// </summary>
    /// <param name="legId">The leg of the party.</param>
    /// <param name="call">The call to the other number.</param>
    /// <param name="interactionId">The mark, if the sender wants to be told.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The leg to the other number.</returns>
    public async Task<SimulatedLeg> TransferAsync(string legId, CarrierDial call, string interactionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(call);

        SimulatedLeg leg = null;

        await CommandAsync("transfer", () =>
        {
            var party = GetLive(legId);

            if (party.State != LegState.Answered)
            {
                throw new CarrierRefusedException("The call is not answered yet.", CarrierRefusal.NotAnswered);
            }

            leg = Add(LegKind.Transfer, call.Number, call.From, GetPlan(call.Number), call);
            leg.PeerId = party.Id;
            leg.InteractionId = interactionId;
            leg.JoinsOnAnswer = true;
            Part(party);
            party.Audio = "ringback";
        }, () => RingOutAsync(leg, call, cancellationToken), () => leg.IsUnheard = true);

        return leg;
    }

    /// <summary>
    /// Says a last message, and hangs up after it.
    /// </summary>
    /// <param name="legId">The leg.</param>
    /// <param name="text">The message.</param>
    public async Task EndWithMessageAsync(string legId, string text)
    {
        await PlayAsync(legId, $"last:{text}");
        var leg = Find(legId);
        Later(TimeSpan.FromSeconds(6), leg, "said", () => EndAsync(leg, HangupCause.NormalClearing, byParty: false));
    }

    /// <summary>
    /// The person or the agent's phone hangs up.
    /// </summary>
    /// <param name="leg">The leg.</param>
    public void HangUpByParty(SimulatedLeg leg)
    {
        ArgumentNullException.ThrowIfNull(leg);
        End(leg, leg.State == LegState.Answered ? HangupCause.NormalClearing : HangupCause.Rejected, byParty: true);
    }

    private SimulatedLeg Add(LegKind kind, string party, string ownNumber, CustomerPlan plan, CarrierDial call)
        => Register(new SimulatedLeg
        {
            Id = NextId(),
            Kind = kind,
            Party = party,
            OwnNumber = ownNumber,
            Plan = plan,
            DecisionId = call?.DecisionId,
            ActivityId = call?.ActivityId,
            DetectsMachines = call?.DetectsMachines == true,
            ClientState = call?.ClientState,
            CreatedUtc = UtcNow,
        });

    private SimulatedLeg Register(SimulatedLeg leg)
    {
        _legs.Add(leg.Id, leg);
        _ordered.Add(leg);
        Trace("leg", $"{leg.Id} {leg.Kind} {leg.Party}");

        return leg;
    }

    private string NextId()
        => $"sim-{(_ordered.Count + 1).ToString(CultureInfo.InvariantCulture)}";

    private async Task RingAsync(SimulatedLeg leg)
    {
        leg.State = LegState.Ringing;
        await NotifyAsync(leg, LegState.Ringing);
    }

    private void Answered(SimulatedLeg leg)
    {
        leg.State = LegState.Answered;
        leg.AnsweredUtc = UtcNow;
        leg.AloneSinceUtc = UtcNow;
        Trace("answered", leg.Id);
        WaitAlone(leg);
    }

    private void WaitAlone(SimulatedLeg leg)
    {
        if (leg.Kind == LegKind.Agent)
        {
            var aloneSince = leg.AloneSinceUtc;
            var peer = Find(leg.PeerId);

            // An agent doesn't stay on a silent line: in the end they hang up, and the application should have done so before.
            Later(_agentStaysFor, leg, "silent-line", () =>
            {
                leg.IsForgotten = leg.AloneSinceUtc == aloneSince && !leg.IsReleaseLost && peer?.EndToldUtc < UtcNow.AddSeconds(-30);

                return leg.AloneSinceUtc is not null && leg.AloneSinceUtc == aloneSince
                    ? EndAsync(leg, HangupCause.NormalClearing, byParty: true)
                    : Task.CompletedTask;
            });

            return;
        }

        if (!leg.IsOutside || leg.Plan?.Answer == CustomerAnswer.Machine)
        {
            return;
        }

        var since = leg.AloneSinceUtc;

        Later(TimeSpan.FromMilliseconds(leg.Plan.PatienceMs), leg, "lost-patience", () => leg.AloneSinceUtc is not null && leg.AloneSinceUtc == since
            ? EndAsync(leg, HangupCause.NormalClearing, byParty: true)
            : Task.CompletedTask);
    }

    private void Join(SimulatedLeg one, SimulatedLeg other)
    {
        one.JoinedTo.Add(other.Id);
        other.JoinedTo.Add(one.Id);
        Trace("joined", $"{one.Id} {other.Id}");

        foreach (var leg in new[] { one, other })
        {
            leg.AloneSinceUtc = null;
            leg.Audio = null;

            if (leg.FirstJoinedUtc is null)
            {
                leg.FirstJoinedUtc = UtcNow;

                if (leg.IsOutside && leg.Plan?.Answer != CustomerAnswer.Machine)
                {
                    Later(TimeSpan.FromMilliseconds(leg.Plan.TalkMs), leg, "said-goodbye", () => EndAsync(leg, HangupCause.NormalClearing, byParty: true));
                }
            }
        }
    }

    private void Part(SimulatedLeg leg)
    {
        var left = new List<SimulatedLeg>();

        foreach (var id in leg.JoinedTo.ToArray())
        {
            var other = _legs[id];
            other.JoinedTo.Remove(leg.Id);
            other.PeerId = leg.Id;

            if (other is { IsLive: true, JoinedTo.Count: 0 })
            {
                other.AloneSinceUtc = UtcNow;
                WaitAlone(other);

                if (other.EndsWithPeer)
                {
                    left.Add(other);
                }
            }
        }

        leg.JoinedTo.Clear();

        if (leg.State == LegState.Answered)
        {
            leg.AloneSinceUtc = UtcNow;
            WaitAlone(leg);
        }

        foreach (var other in left)
        {
            End(other, HangupCause.NormalClearing, byParty: false);
        }
    }

    private Task EndAsync(SimulatedLeg leg, HangupCause cause, bool byParty)
    {
        End(leg, cause, byParty);

        return Task.CompletedTask;
    }

    private void End(SimulatedLeg leg, HangupCause cause, bool byParty)
    {
        if (!leg.IsLive)
        {
            return;
        }

        leg.State = LegState.Ended;
        leg.EndedUtc = UtcNow;
        leg.Cause = cause;
        leg.EndedByParty = byParty;
        Part(leg);
        leg.AloneSinceUtc = null;
        EndTransfer(leg);
        Trace("ended", $"{leg.Id} {cause}{(byParty ? " by party" : string.Empty)}");
        Soon(leg, LegState.Ended, cause);
    }

    // Two outside parties who were joined end together. One who waited for the other stays, and hears the ringing stop.
    private void EndTransfer(SimulatedLeg leg)
    {
        if (leg.Kind != LegKind.Transfer)
        {
            foreach (var target in _ordered.Where(item => item.IsLive && item.Kind == LegKind.Transfer && item.PeerId == leg.Id).ToArray())
            {
                End(target, target.State == LegState.Answered ? HangupCause.NormalClearing : HangupCause.Canceled, byParty: false);
            }

            return;
        }

        if (Find(leg.PeerId) is not { IsLive: true } party)
        {
            return;
        }

        if (leg.AnsweredUtc is not null)
        {
            End(party, HangupCause.NormalClearing, byParty: false);

            return;
        }

        party.Audio = null;
        party.AloneSinceUtc = UtcNow;
        WaitAlone(party);
    }

    private void GiveVerdict(SimulatedLeg leg)
    {
        var isMachine = leg.Plan.Answer == CustomerAnswer.Machine;

        if (_faults.Pass(CarrierFaults.Line, "verdict") is not null)
        {
            isMachine = !isMachine;
        }

        Soon(leg, LegState.Answered, verdict: isMachine ? AnswerClassification.Machine : AnswerClassification.Human);
    }

    private SimulatedLeg GetLive(string legId)
        => Find(legId) is { IsLive: true } leg ? leg : throw new CarrierRefusedException("The call is over, or there never was one.", CarrierRefusal.CallOver);

    // What follows at the carrier goes on also when the sender never hears that the request arrived.
    private async Task CommandAsync(string name, Action effect, Func<Task> follow = null, Action unheard = null)
    {
        var fault = _faults.Pass(CarrierFaults.Command, name);

        if (fault is not null)
        {
            Trace("fault", $"{name} {fault.Kind}");
        }

        if (!IsReachable)
        {
            throw new CarrierUnreachableException("The carrier is down.");
        }

        switch (fault?.Kind)
        {
            case CarrierFaults.Refused:
                throw new CarrierRefusedException("The carrier refused the request.");

            case CarrierFaults.Error:
                throw new CarrierUnreachableException("The connection was lost before the request arrived.");

            case CarrierFaults.NoAnswer:
                effect();
                unheard?.Invoke();
                await (follow?.Invoke() ?? Task.CompletedTask);

                throw new CarrierUnreachableException("The connection was lost before the answer came.");

            default:
                effect();
                await (follow?.Invoke() ?? Task.CompletedTask);

                break;
        }
    }

    private void Soon(SimulatedLeg leg, LegState state, HangupCause? cause = null, AnswerClassification? verdict = null)
        => Send(Record(leg, state, cause, verdict));

    private async Task NotifyAsync(SimulatedLeg leg, LegState state, CancellationToken cancellationToken = default)
    {
        var notice = Record(leg, state, cause: null, verdict: null);

        if (_faults.Pass(CarrierFaults.Timing, GetName(state)) is { Kind: CarrierFaults.Early })
        {
            Trace("fault", $"webhook {CarrierFaults.Early}");
            await TellAsync(notice, cancellationToken);

            return;
        }

        Send(notice);
    }

    private Task TellAsync(CarrierNotice notice, CancellationToken cancellationToken)
    {
        if (notice is { State: LegState.Ended, Event: null })
        {
            notice.Leg.EndToldUtc ??= UtcNow;
        }

        return Deliver(notice, cancellationToken);
    }

    private CarrierNotice Record(SimulatedLeg leg, LegState state, HangupCause? cause, AnswerClassification? verdict)
    {
        var notice = new CarrierNotice($"notice-{(_notices.Count + 1).ToString(CultureInfo.InvariantCulture)}", leg, state, UtcNow, cause, verdict);
        _notices.Add(notice);

        return notice;
    }

    private void Send(CarrierNotice notice)
    {
        var fault = _faults.Pass(CarrierFaults.Webhook, GetName(notice));
        var delay = _random.Stream("webhook-delay").NextLogNormal(TimeSpan.FromMilliseconds(120), 0.5);
        var name = $"webhook {notice.Id} {notice.Leg.Id} {(notice.Verdict is { } verdict ? verdict.ToString() : notice.Event ?? notice.State.ToString())}";

        if (fault is not null)
        {
            Trace("fault", $"{name} {fault.Kind}");
        }

        switch (fault?.Kind)
        {
            case CarrierFaults.Lost:
                // Nobody is told of the call, and nothing asks for it: the caller hears the ringing until they give up.
                notice.Leg.IsUnheard |= notice is { State: LegState.Initiated, Leg.Kind: LegKind.Caller, Event: null };
                notice.Leg.IsAnswerLost |= notice is { State: LegState.Answered, Verdict: null, Event: null };
                return;

            case CarrierFaults.Late:
                delay += CarrierFaults.GetDuration(fault);

                break;

            case CarrierFaults.Twice:
                Post(delay + TimeSpan.FromMilliseconds(400), name + " again", notice);

                break;
        }

        Post(delay, name, notice);
    }

    private void Post(TimeSpan delay, string name, CarrierNotice notice)
    {
        var at = _queue.Clock.GetUtcNow() + delay;

        // A carrier that cannot reach anybody sends its messages when it is back.
        _queue.ScheduleAt(at < _outageUntil ? _outageUntil + delay : at, name, token => TellAsync(notice, token));
    }

    private void Later(TimeSpan delay, SimulatedLeg leg, string what, Func<Task> action)
        => _queue.Schedule(delay, $"carrier {leg.Id} {what}", _ => leg.IsLive ? action() : Task.CompletedTask);

    private void Later(TimeSpan delay, SimulatedLeg leg, LegState onlyIn, string what, Func<Task> action)
        => Later(delay, leg, what, () => leg.State == onlyIn ? action() : Task.CompletedTask);

    private void Trace(string kind, string details)
        => _trace.Add(_queue.Clock.GetUtcNow(), kind, details);

    private static string GetName(LegState state)
        => state switch
        {
            LegState.Initiated => "initiated",
            LegState.Ringing => "ringing",
            LegState.Answered => "answered",
            _ => "ended",
        };

    private static string GetName(CarrierNotice notice)
        => notice.Event ?? GetName(notice.State);
}
