namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about tickets, their targets and the times a visit can be booked at, at the company's moment.
/// </summary>
public sealed class ServiceAnswers
{
    private readonly ReferenceTables _tables;
    private readonly DateTime _moment;
    private readonly ServiceRules _rules;

    internal ServiceAnswers(ReferenceTables tables, DateTime moment)
    {
        _tables = tables;
        _moment = moment;
        _rules = tables.ReadJson<ServiceRules>("service");

        Tickets = tables["tickets"].ToDictionary(row => row.Key, Follow, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets how every ticket stands, by its key.
    /// </summary>
    public IReadOnlyDictionary<string, TicketAnswer> Tickets { get; }

    /// <summary>
    /// Gets the open tickets that miss a target before a moment later today, by their keys, with the targets.
    /// </summary>
    /// <param name="before">The moment, in the company's time zone.</param>
    /// <returns>The tickets.</returns>
    public IReadOnlyDictionary<string, IReadOnlyList<TicketTarget>> MissedBefore(DateTime before)
        => Tickets.Values
            .Select(ticket => (ticket.Key, Targets: ticket.MissedBefore(_moment, before)))
            .Where(entry => entry.Targets.Count > 0)
            .ToDictionary(entry => entry.Key, entry => entry.Targets, StringComparer.Ordinal);

    /// <summary>
    /// Gets the times a visit can be booked at.
    /// </summary>
    /// <param name="appointmentType">The key of the kind of visit.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <returns>The times, earliest first.</returns>
    public IReadOnlyList<SlotAnswer> FreeSlots(string appointmentType, DateOnly from, DateOnly to)
    {
        var type = _tables.Find("appointment-types", appointmentType);
        var earliest = _moment.AddMinutes(type.Integer("noticeMinutes"));
        var latest = _moment.AddDays(type.Integer("horizonDays"));
        var visits = _tables["visits"].Where(row => row["status"] == "Confirmed").ToLookup(row => row["technician"], StringComparer.Ordinal);
        var blocks = _tables["technician-blocks"].ToLookup(row => row["technician"], StringComparer.Ordinal);
        var free = new SortedDictionary<DateTime, List<string>>();

        foreach (var technician in type["technicians"].Split(' ').Order(StringComparer.Ordinal))
        {
            var hours = _tables.Find("technicians", technician);

            for (var day = from; day <= to; day = day.AddDays(1))
            {
                if (!_rules.Hours.IsOpenOn(day) || IsFull(visits[technician], type, day))
                {
                    continue;
                }

                var closes = day.ToDateTime(ParseTime(hours["end"]));

                for (var start = day.ToDateTime(ParseTime(hours["start"])); start.AddMinutes(type.Integer("durationMinutes")) <= closes; start = start.AddMinutes(type.Integer("slotMinutes")))
                {
                    if (start >= earliest && start < latest && !visits[technician].Any(visit => Collides(visit, type, start)) && !blocks[technician].Any(block => IsBlocked(block, type, start)))
                    {
                        free.TryAdd(start, []);
                        free[start].Add(technician);
                    }
                }
            }
        }

        return [.. free.Select(entry => new SlotAnswer(entry.Key, entry.Value))];
    }

    private static TimeOnly ParseTime(string value)
        => TimeOnly.ParseExact(value, "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private static bool IsFull(IEnumerable<ReferenceRow> visits, ReferenceRow type, DateOnly day)
        => type.Integer("maxPerDay") is > 0 and var most && visits.Count(visit => visit["type"] == type.Key && DateOnly.FromDateTime(visit.Time("startsAt").Value) == day) >= most;

    // Both visits keep their own free time after them.
    private bool Collides(ReferenceRow visit, ReferenceRow type, DateTime start)
    {
        var other = _tables.Find("appointment-types", visit["type"]);
        var otherStart = visit.Time("startsAt").Value;
        var otherEnd = otherStart.AddMinutes(other.Integer("durationMinutes"));
        var end = start.AddMinutes(type.Integer("durationMinutes"));

        return start < otherEnd.AddMinutes(other.Integer("bufferAfterMinutes")) && otherStart < end.AddMinutes(type.Integer("bufferAfterMinutes"));
    }

    private static bool IsBlocked(ReferenceRow block, ReferenceRow type, DateTime start)
        => start < block.Time("end") && block.Time("start") < start.AddMinutes(type.Integer("durationMinutes") + type.Integer("bufferAfterMinutes"));

    private TicketAnswer Follow(ReferenceRow row)
    {
        var (status, priority) = ("New", row["priority"]);
        var created = row.Time("createdAt").Value;
        var clocks = new List<TargetClock>();
        var answered = false;
        var solvedAt = created;

        Start("FirstResponse", created);
        Start("Resolution", created);

        foreach (var entry in _tables["ticket-events"].Where(entry => entry["ticket"] == row.Key).OrderBy(entry => entry.Time("at")))
        {
            var at = entry.Time("at").Value;

            switch (entry["kind"])
            {
                case "Note":
                    break;

                case "Reply":
                    answered = true;
                    Each(["FirstResponse", "NextResponse"], clock => clock.End("Completed", at));
                    status = status == "New" ? "Open" : status;
                    break;

                case "Customer":
                    Receive(at);
                    break;

                case "Wait":
                    ReopenIfSolved(at);
                    status = "Pending";
                    Each(null, clock => clock.Pause(at));
                    break;

                // Something the company waits for itself keeps the time running.
                case "Hold":
                    ReopenIfSolved(at);
                    status = "OnHold";
                    Each(null, clock => clock.Resume(at));
                    break;

                case "Solve":
                    status = "Solved";
                    solvedAt = at;
                    Each(["Resolution"], clock => clock.End("Completed", at));
                    Each(null, clock => clock.End("Cancelled", at));
                    break;

                case "Close":
                    status = "Closed";
                    Each(null, clock => clock.End("Cancelled", at));
                    break;

                case "Priority:high" or "Priority:urgent" or "Priority:normal" or "Priority:low":
                    priority = entry["kind"]["Priority:".Length..];
                    Each(null, clock => clock.Retarget(Minutes(clock.Metric), at));
                    break;

                case var kind:
                    throw new InvalidOperationException($"The calculator has no event '{kind}' of a ticket.");
            }
        }

        return new TicketAnswer(row.Key, row["desk"], status, priority, row["assignee"], [.. clocks.Select(clock => clock.Answer())]);

        void Receive(DateTime at)
        {
            if (status == "Closed")
            {
                throw new InvalidOperationException($"The customer can't write on '{row.Key}' after it was closed.");
            }

            // So late, the reply would be a new ticket, which is a row of its own.
            if (status == "Solved" && solvedAt.AddDays(_rules.ReopenWindowDays) < at)
            {
                throw new InvalidOperationException($"The customer can't open '{row.Key}' again more than {_rules.ReopenWindowDays} days after it was solved.");
            }

            if (answered && !clocks.Any(clock => clock.Metric == "NextResponse" && clock.IsActive))
            {
                Start("NextResponse", at);
            }

            ReopenIfSolved(at);

            if (status is "Solved" or "Pending")
            {
                status = "Open";
                Each(null, clock => clock.Resume(at));
            }
        }

        void ReopenIfSolved(DateTime at)
        {
            if (status == "Solved")
            {
                clocks.Last(clock => clock.Metric == "Resolution").Reopen(at);
            }
        }

        void Start(string metric, DateTime at)
            => clocks.Add(new TargetClock(_rules.Hours, metric, Minutes(metric), at));

        int Minutes(string metric)
            => _tables.Find("service-targets", priority).Integer($"{char.ToLowerInvariant(metric[0])}{metric.AsSpan(1)}Minutes");

        void Each(string[] metrics, Action<TargetClock> change)
        {
            foreach (var clock in clocks.Where(clock => clock.IsActive && (metrics is null || metrics.Contains(clock.Metric))))
            {
                change(clock);
            }
        }
    }

    // The time one target has used.
    private sealed class TargetClock(ServiceHours hours, string metric, int minutes, DateTime since)
    {
        private TimeSpan _target = TimeSpan.FromMinutes(minutes);
        private TimeSpan _used;
        private DateTime _since = since;
        private DateTime? _ended;
        private DateTime? _missed;
        private DateTime? _due = hours.Add(since, TimeSpan.FromMinutes(minutes));

        public string Metric => metric;

        public string State { get; private set; } = "Running";

        public bool IsActive => State is "Running" or "Paused";

        public void Pause(DateTime at)
        {
            Settle(at);
            State = "Paused";
        }

        public void Resume(DateTime at)
        {
            if (State == "Paused")
            {
                Run(at);
            }
        }

        public void Reopen(DateTime at)
        {
            _ended = null;
            Run(at);
        }

        public void Retarget(int minutes, DateTime at)
        {
            Settle(at);
            _target = TimeSpan.FromMinutes(minutes);

            if (State == "Running")
            {
                Run(at);
            }
        }

        public void End(string state, DateTime at)
        {
            Settle(at);
            State = state;
            _ended = at;
        }

        public TicketTarget Answer()
            => new(metric, State, State == "Paused" ? null : _due, _ended, _missed);

        private void Run(DateTime at)
        {
            State = "Running";
            _since = at;
            _due = hours.Add(at, _target - _used);
        }

        private void Settle(DateTime at)
        {
            if (State == "Running")
            {
                _missed ??= _due < at ? _due : null;
                _used += hours.Between(_since, at);
                _since = at;
            }
        }
    }
}
