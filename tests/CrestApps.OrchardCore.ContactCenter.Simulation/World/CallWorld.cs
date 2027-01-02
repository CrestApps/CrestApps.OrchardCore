using Stopwatch = System.Diagnostics.Stopwatch;
using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Reference;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// One run: the site, the carrier, the agents and the people, with everything that happens in one queue. An event runs to its
/// end, with all the work it started, before the next one.
/// </summary>
public sealed partial class CallWorld
{
    // Real time an event gets before it is taken to be waiting for a moment of the simulated clock.
    private static readonly TimeSpan _realPatience = TimeSpan.FromMilliseconds(400);

    private readonly SimulatedSite _site;
    private readonly CallScenario _scenario;
    private readonly SimulationRandom _random;
    private readonly Dictionary<string, int> _records = new(StringComparer.Ordinal);
    private readonly List<BrokenRule> _broken = [];
    private readonly List<string> _log = [];
    private readonly Dictionary<string, CarrierNotice> _delivered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _stops = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Agreement> _agreements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _retries = new(StringComparer.Ordinal);
    private ContactCenterDeadlineScheduler _deadlines;
    private FaultInjector _faults;

    private CallWorld(SimulatedSite site, CallScenario scenario)
    {
        _site = site;
        _scenario = scenario;
        _random = new SimulationRandom(SimulationSeed.Parse(scenario.Seed));
        Work = new ScheduledWork(site, _random.Stream("tasks"), Trace);
    }

    /// <summary>
    /// Gets what happened.
    /// </summary>
    public SimulationTrace Trace { get; } = new();

    /// <summary>
    /// Gets the background tasks.
    /// </summary>
    public ScheduledWork Work { get; }

    /// <summary>
    /// Gets the carrier.
    /// </summary>
    public SimulatedCarrier Carrier => _site.Carrier;

    /// <summary>
    /// Gets the site.
    /// </summary>
    public SimulatedSite Site => _site;

    /// <summary>
    /// Gets the errors the application logged.
    /// </summary>
    public IReadOnlyList<string> Log => _log;

    /// <summary>
    /// Gets the scenario.
    /// </summary>
    public CallScenario Scenario => _scenario;

    /// <summary>
    /// Gets how many events ran.
    /// </summary>
    public int Events { get; private set; }

    /// <summary>
    /// Gets the moment it is.
    /// </summary>
    public DateTime UtcNow => _site.Queue.Clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Gets or sets how long a run may go on after the last thing from outside.
    /// </summary>
    public TimeSpan LongestRun { get; set; } = TimeSpan.FromHours(3);

    /// <summary>
    /// Gets or sets which broken rule ends the run at once. The run goes on to its end when nothing is set.
    /// </summary>
    public Func<BrokenRule, bool> StopsAt { get; set; }

    /// <summary>
    /// Runs a scenario.
    /// </summary>
    /// <param name="site">The site.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="configure">Changes the run before it starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The run, after it.</returns>
    public static async Task<CallWorld> RunAsync(SimulatedSite site, CallScenario scenario, Action<CallWorld> configure = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(scenario);

        var world = new CallWorld(site, scenario);
        await world.StartAsync();
        configure?.Invoke(world);
        await world.RunAsync(cancellationToken);

        return world;
    }

    /// <summary>
    /// Gets what the run came to.
    /// </summary>
    /// <returns>The result.</returns>
    public ScenarioResult GetResult()
        => new(Trace, _broken) { Faults = _faults.Happened };

    private async Task StartAsync()
    {
        _faults = _scenario.Faults is null
            ? new FaultInjector(CarrierFaults.Usual, _random.Stream("faults"))
            : new FaultInjector(_scenario.Faults);

        await _site.ResetAsync(_scenario.Settings.Start, queue => new SimulatedCarrier(queue, _faults, _random.Stream("carrier"), Trace));

        var plans = _scenario.Operations
            .Where(operation => operation.Kind != CallOperationKind.CallIn && operation.Customer is not null)
            .DistinctBy(operation => operation.Person)
            .ToDictionary(operation => People.GetNumber(operation.Person), operation => operation.Customer, StringComparer.Ordinal);

        Carrier.GetPlan = number => plans.GetValueOrDefault(number) ?? new CustomerPlan(CustomerAnswer.Person, 3_000, 20_000, 15_000);
        Carrier.Deliver = DeliverAsync;

        _deadlines = await _site.InScopeAsync(services => Task.FromResult((ContactCenterDeadlineScheduler)services.GetRequiredService<IContactCenterDeadlineScheduler>()));
        await _site.InScopeAsync(services => SimulatedContactCenter.CreateCampaignAsync(services, _scenario.Settings, _site.Face.ProviderName));
        await Work.DiscoverAsync();

        foreach (var plan in _scenario.Agents)
        {
            AddAgent(plan);
        }

        _pendingOperations = _scenario.Operations.Count;

        foreach (var operation in _scenario.Operations)
        {
            _site.Queue.Schedule(TimeSpan.FromMilliseconds(operation.AfterMs), $"{operation.Kind} {operation.Person}{operation.Agent}{operation.Action}", token => ApplyAsync(operation, token));
        }

        ScheduleMinute();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var lastOperation = _scenario.Operations.Count == 0 ? 0 : _scenario.Operations.Max(operation => operation.AfterMs);
        var end = _scenario.Settings.Start + TimeSpan.FromMilliseconds(lastOperation) + LongestRun;

        while (_site.Queue.NextAt is { } next && next <= end)
        {
            await StepAsync(cancellationToken);

            // What comes after a broken rule is often stuck, and says nothing new.
            if (StopsAt is not null && _broken.Any(StopsAt))
            {
                return;
            }

            if (await IsQuietAsync(cancellationToken))
            {
                break;
            }
        }

        foreach (var request in _site.Face.UnknownRequests.Distinct(StringComparer.Ordinal))
        {
            Break("exception", $"The application asked the carrier for something nobody simulates: {request}");
        }

        await FinishAsync(cancellationToken);

        if (RepeatsMessages)
        {
            await RepeatMessagesAsync(cancellationToken);
        }
    }

    private async Task StepAsync(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var step = _site.Queue.RunNextAsync(cancellationToken);
        await FinishAsync(step, cancellationToken);
        Events++;

        if (step.Result is { } ran && ran.Name != "timer" && !ran.Name.StartsWith("carrier", StringComparison.Ordinal))
        {
            Trace.Add(_site.Queue.Clock.GetUtcNow(), "ran", ran.Name);
        }

        await FinishAsync(_deadlines.WhenIdleAsync(), cancellationToken);
        KeepLog();
        Measure(step.Result?.Name.Split(' ')[0], started);
        started = Stopwatch.GetTimestamp();
        await ObserveAsync(cancellationToken);
        Measure("observe", started);
    }

    // Almost always the work simply ends. Work that waits for a moment, such as one that looks again in a second, gets there
    // only when the clock moves, and the clock moves only with the queue.
    private async Task FinishAsync(Task work, CancellationToken cancellationToken)
    {
        while (!work.IsCompleted)
        {
            if (!await work.EndsWithinAsync(_realPatience, cancellationToken: cancellationToken) && _site.Queue.Clock.WaitingCount > 0)
            {
                var ran = await _site.Queue.RunNextAsync(cancellationToken);
                Trace.Add(_site.Queue.Clock.GetUtcNow(), "ran-while-waiting", ran?.Name);
            }
        }

        await work;
    }

    // What the application logs holds ids that differ from run to run, so it is in the trace only when asked for.
    private void KeepLog()
    {
        foreach (var entry in _site.Errors.Take())
        {
            _log.Add(entry);

            if (SiteErrors.Level < LogLevel.Error)
            {
                Trace.Add(_site.Queue.Clock.GetUtcNow(), "log", entry);
            }
        }
    }

    private void ScheduleMinute()
    {
        var now = _site.Queue.Clock.GetUtcNow();
        var next = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero).AddMinutes(1);

        _site.Queue.ScheduleAt(next, "minute", async token =>
        {
            await Work.RunDueAsync(token);
            ScheduleMinute();
        });
    }

    private async Task ApplyAsync(CallOperation operation, CancellationToken cancellationToken)
    {
        _pendingOperations--;

        switch (operation.Kind)
        {
            case CallOperationKind.Record:
                await LoadRecordAsync(operation);

                break;

            case CallOperationKind.CallIn:
                await Carrier.CallInAsync(People.GetNumber(operation.Person), SimulatedVoiceProvider.OwnNumber, operation.Customer, cancellationToken);

                break;

            case CallOperationKind.Agent:
                await GetAgent(operation.Agent).DoAsync(operation, cancellationToken);

                break;

            case CallOperationKind.Stops:
                await StopAsync(People.GetNumber(operation.Person), cancellationToken);

                break;

            case CallOperationKind.Outage:
                Carrier.StartOutage(TimeSpan.FromMilliseconds(operation.DurationMs));

                break;
        }
    }

    private Task LoadRecordAsync(CallOperation operation)
        => _site.InScopeAsync(async services =>
        {
            await AgreeAsync(services, operation);

            var manager = services.GetRequiredService<IOmnichannelActivityManager>();
            var activity = await manager.NewAsync();
            activity.Kind = ActivityKind.Call;
            activity.Channel = "Phone";
            activity.CampaignId = SimulatedContactCenter.CampaignId;
            activity.DialerProfileId = SimulatedContactCenter.ProfileId;
            activity.PreferredDestination = People.GetNumber(operation.Person);
            activity.ScheduledUtc = UtcNow;
            activity.CreatedUtc = UtcNow;
            activity.MaxAttempts = _scenario.Settings.MaxAttempts;
            await manager.CreateAsync(activity);
            _records.TryAdd(activity.ItemId, operation.Person);

            var dialer = services.GetRequiredService<IActivityDialerContributor>();
            var profile = await dialer.FindByIdAsync(SimulatedContactCenter.ProfileId);
            activity.Source = profile.ActivitySource;
            await manager.UpdateAsync(activity);
            await dialer.EnqueueAsync(activity.ItemId, SimulatedContactCenter.CampaignId, profile);
        });

    private async Task AgreeAsync(IServiceProvider services, CallOperation operation)
    {
        var number = People.GetNumber(operation.Person);

        if (operation.Agreed is not { } strength || _agreements.ContainsKey(number))
        {
            return;
        }

        var givenUtc = UtcNow.AddDays(-30);
        var result = await services.GetRequiredService<IConsentGrantService>().RecordAsync(new ConsentGrantRequest
        {
            Channel = ConsentChannels.Phone,
            Address = number,
            Kind = strength switch
            {
                AgreementStrength.Signed => ConsentGrantKind.ExpressWritten,
                AgreementStrength.Said => ConsentGrantKind.Express,
                _ => ConsentGrantKind.Implied,
            },
            Basis = strength == AgreementStrength.Implied ? "inquiry" : null,
            Purposes = [ConsentPurposes.Marketing],
            Technologies = [nameof(OutboundTechnology.AutomatedDialing)],
            Method = strength == AgreementStrength.Implied ? ConsentGrantMethods.Implied : ConsentGrantMethods.WebForm,
            Wording = "You may call me about offers, also with an automatic dialer.",
            Form = "simulator",
            GivenUtc = givenUtc,
            Source = "simulator",
        });

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"The consent of {number} could not be recorded: {string.Join(", ", result.Problems)}.");
        }

        _agreements.Add(number, new Agreement(
            strength,
            strength == AgreementStrength.Implied ? "inquiry" : null,
            ForTexts: false,
            ContactReason.Selling,
            NamesMadeVoice: false,
            NamesAutodialer: true,
            givenUtc,
            TakenBackUtc: null));
    }

    private async Task StopAsync(string number, CancellationToken cancellationToken)
    {
        await _site.InScopeAsync(services => services.GetRequiredService<IConsentService>().RecordAsync(
            ConsentChannels.Phone,
            number,
            new ConsentChange { OptedOut = true, Source = "simulator", ReceivedUtc = UtcNow },
            cancellationToken));

        _stops.TryAdd(number, UtcNow);
        Trace.Add(Now, "stops", number);
    }

    private async Task DeliverAsync(CarrierNotice notice, CancellationToken cancellationToken)
    {
        try
        {
            await _site.Face.DeliverAsync(notice, cancellationToken);
            _delivered.TryAdd(notice.Id, notice);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            Trace.Add(_site.Queue.Clock.GetUtcNow(), "webhook-failed", $"{notice.Id} {exception.GetType().Name}");

            // The durable inbox of an adapter tries again after a while.
            if (_retries.TryAdd(notice.Id, 0) || _retries[notice.Id] < 5)
            {
                _retries[notice.Id]++;
                _site.Queue.Schedule(TimeSpan.FromSeconds(5 * _retries[notice.Id]), $"webhook {notice.Id} {notice.Leg.Id} retry", token => DeliverAsync(notice, token));
            }
            else
            {
                Break("exception", $"The message {notice.Id} about {notice.Leg.Id} could not be handled: {exception}");
            }
        }
    }


    private void Break(string ruleId, string message, IReadOnlyDictionary<string, string> state = null)
    {
        if (_broken.Any(rule => rule.RuleId == ruleId && rule.Message == message))
        {
            return;
        }

        _broken.Add(new BrokenRule(ruleId, message, state));
        Trace.Add(_site.Queue.Clock.GetUtcNow(), "broken", $"{ruleId}: {message.Split('\n')[0]}");
    }

    /// <summary>
    /// Gets how much real time went into what.
    /// </summary>
    public IDictionary<string, (int Count, TimeSpan Time)> Times { get; } = new SortedDictionary<string, (int Count, TimeSpan Time)>(StringComparer.Ordinal);

    internal void Measure(string what, long started)
    {
        var (count, time) = Times.TryGetValue(what ?? "nothing", out var known) ? known : default;
        Times[what ?? "nothing"] = (count + 1, time + Stopwatch.GetElapsedTime(started));
    }

    private static string Format(TimeSpan duration)
        => duration.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";
}
