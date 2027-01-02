using System.Globalization;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about hours, pay and time off at the company's moment. Taxes are left out: they are the work of the tax
/// rules, which have tests of their own.
/// </summary>
public sealed class PeopleAnswers
{
    private static readonly Dictionary<string, decimal> _multipliers = new(StringComparer.Ordinal) { ["OT"] = 1.5m, ["HOL"] = 1.5m };

    private readonly ReferenceTables _tables;
    private readonly DateTime _moment;
    private readonly PeopleRules _rules;

    internal PeopleAnswers(ReferenceTables tables, DateTime moment)
    {
        _tables = tables;
        _moment = moment;
        _rules = tables.ReadJson<PeopleRules>("people");

        Timesheets = ReadTimesheets().ToDictionary(sheet => (sheet.Staff, sheet.PeriodStart));
        Runs = _tables["pay-runs"].ToDictionary(row => row.Key, IReadOnlyDictionary<string, PayAnswer> (row) => Pay(row.Date("periodStart").Value, row), StringComparer.Ordinal);
        Current = Pay(_rules.CurrentPeriod, run: null);
        UnpaidTimesheets = [.. Timesheets.Values.Where(sheet => sheet.PeriodStart < _rules.CurrentPeriod && !sheet.IsPaid)];
        Vacation = _tables["pay"].Where(row => row.Number("vacationHours") > 0m).ToDictionary(row => row.Key, VacationLeft, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets every time sheet, by the person's key and the first day of the period.
    /// </summary>
    public IReadOnlyDictionary<(string Staff, DateOnly PeriodStart), TimesheetAnswer> Timesheets { get; }

    /// <summary>
    /// Gets what the finished pay runs paid, by the run's key and the person's key.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, PayAnswer>> Runs { get; }

    /// <summary>
    /// Gets what everyone earned in the period that is still to be paid, by the person's key, with who can't be paid yet.
    /// </summary>
    public IReadOnlyDictionary<string, PayAnswer> Current { get; }

    /// <summary>
    /// Gets the time sheets of earlier periods that no pay run paid.
    /// </summary>
    public IReadOnlyList<TimesheetAnswer> UnpaidTimesheets { get; }

    /// <summary>
    /// Gets the hours of vacation everyone has left today, by the person's key. Approved vacation that lies ahead is still in
    /// them.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> Vacation { get; }

    private static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private IEnumerable<TimesheetAnswer> ReadTimesheets()
    {
        foreach (var person in _tables["pay"].Where(row => row["schedule"] is not null))
        {
            var staff = _tables.Find("staff", person.Key);

            for (var start = _rules.FirstPeriod; start <= _rules.CurrentPeriod; start = start.AddDays(14))
            {
                if (staff.Date("hireDate") > start.AddDays(13) || staff.Date("terminationDate") < start)
                {
                    continue;
                }

                var special = _tables["time-sheet-cases"].SingleOrDefault(row => row["staff"] == person.Key && row.Date("periodStart") == start);
                var status = special?["status"] ?? "Locked";
                var run = _tables["pay-runs"].SingleOrDefault(row => row.Date("periodStart") == start);
                var decided = special?.Time("decidedAt");

                yield return new TimesheetAnswer(person.Key, start, status, Hours(person, staff, start), run is not null && status == "Locked" && (decided is null || decided <= run.Time("calculatedAt")));
            }
        }
    }

    private Dictionary<(DateOnly Day, string Code), decimal> Hours(ReferenceRow person, ReferenceRow staff, DateOnly start)
    {
        var schedule = _tables.Find("work-schedules", person["schedule"]);
        var weekdays = schedule["weekdays"].Split(' ').Select(Enum.Parse<DayOfWeek>).ToHashSet();
        var hours = new Dictionary<(DateOnly Day, string Code), decimal>();
        var week = 0m;

        for (var day = start; day < start.AddDays(14); day = day.AddDays(1))
        {
            if (day.DayOfWeek == DayOfWeek.Sunday)
            {
                week = 0m;
            }

            if (day < staff.Date("hireDate") || day > (staff.Date("terminationDate") ?? DateOnly.MaxValue))
            {
                continue;
            }

            var holiday = _rules.Holidays.Contains(day);
            var change = _tables["time-changes"].SingleOrDefault(row => row["staff"] == person.Key && row.Date("date") == day);
            var off = _tables["time-off"].SingleOrDefault(row => row["staff"] == person.Key && row["status"] == "Approved" && row.Date("from") <= day && row.Date("to") >= day);

            if (holiday && staff["employmentType"] == "FullTime")
            {
                hours[(day, "HPAY")] = _rules.HolidayHours;
            }

            if (off is not null && day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                hours[(day, off["type"] == "Sick" ? "SICK" : "PTO")] = _rules.VacationDayHours;
            }

            var worked = change?["kind"] switch
            {
                "Worked" => Length(change),
                "Absent" or "NoClockOut" => 0m,
                null => weekdays.Contains(day.DayOfWeek) && !holiday && off is null ? Length(schedule) : 0m,
                var kind => throw new InvalidOperationException($"The calculator has no change '{kind}' of a day."),
            };
            var regular = Math.Min(worked, Math.Max(0m, _rules.WeeklyOvertimeHours - week));

            Add(day, holiday ? "HOL" : "REG", regular);
            Add(day, "OT", worked - regular);
            week += regular;
        }

        return hours;

        void Add(DateOnly day, string code, decimal value)
        {
            if (value > 0m)
            {
                hours[(day, code)] = value;
            }
        }
    }

    private decimal Length(ReferenceRow row)
    {
        var hours = (decimal)(TimeOnly.Parse(row["end"], CultureInfo.InvariantCulture) - TimeOnly.Parse(row["start"], CultureInfo.InvariantCulture)).TotalHours;

        return hours > _rules.MealAfterHours ? hours - (_rules.MealMinutes / 60m) : hours;
    }

    private Dictionary<string, PayAnswer> Pay(DateOnly start, ReferenceRow run)
    {
        var end = start.AddDays(13);
        var payDate = end.AddDays(_rules.Schedule.PayDateDaysAfterPeriod);
        var answers = new Dictionary<string, PayAnswer>(StringComparer.Ordinal);

        foreach (var person in _tables["pay"])
        {
            var staff = _tables.Find("staff", person.Key);
            var left = person["profileStatus"] == "OnLeave" && person.Date("profileStatusOn") <= end;

            // Nobody is paid for a period they didn't work here in. A finished run has nobody on leave in it either.
            if (staff.Date("hireDate") > end || staff.Date("terminationDate") < start || (run is not null && left))
            {
                continue;
            }

            var sheet = Timesheets.GetValueOrDefault((person.Key, start));
            var other = Others(person, staff, start, end, run).ToList();
            var worked = sheet is null ? [] : Price(person, sheet.Hours).ToList();
            var ready = run is null ? sheet?.Status == "Locked" : sheet?.IsPaid == true;
            var late = LateHours(person, start, run).ToList();
            List<PayLineAnswer> payable = left ? [] : [.. other, .. ready ? worked : [], .. late];

            answers[person.Key] = new PayAnswer(
                person.Key,
                left ? [] : [.. other, .. worked, .. late],
                payable,
                left ? new Dictionary<string, decimal>() : Deductions(person.Key, payDate, payable.Where(line => line.Code != "REIMB").Sum(line => line.Amount)),
                run is null ? [.. Blocks(person, sheet, left)] : []);
        }

        return answers;
    }

    // A time sheet that was locked after its own run was calculated is paid by the next run.
    private IEnumerable<PayLineAnswer> LateHours(ReferenceRow person, DateOnly start, ReferenceRow run)
    {
        var calculatedAt = run?.Time("calculatedAt") ?? _moment;

        foreach (var special in _tables["time-sheet-cases"].Where(row => row["staff"] == person.Key && row["status"] == "Locked" && row.Date("periodStart") < start && row.Time("decidedAt") <= calculatedAt))
        {
            var missedBy = _tables["pay-runs"].Where(row => row.Date("periodStart") >= special.Date("periodStart") && row.Date("periodStart") < start);

            if (missedBy.All(row => row.Time("calculatedAt") < special.Time("decidedAt")))
            {
                foreach (var line in Price(person, Timesheets[(person.Key, special.Date("periodStart").Value)].Hours))
                {
                    yield return line;
                }
            }
        }
    }

    // Days at different rates are on lines of their own. A line is rounded, not a day.
    private static IEnumerable<PayLineAnswer> Price(ReferenceRow person, IReadOnlyDictionary<(DateOnly Day, string Code), decimal> hours)
        => hours.GroupBy(entry => (entry.Key.Code, Rate: RateOn(person, entry.Key.Day))).Select(group =>
        {
            var total = group.Sum(entry => entry.Value);

            return new PayLineAnswer(group.Key.Code, total, group.Key.Rate, Round(total * group.Key.Rate * _multipliers.GetValueOrDefault(group.Key.Code, 1m)));
        });

    private static decimal RateOn(ReferenceRow person, DateOnly day)
    {
        var raise = person["raise"]?.Split(':');

        return raise is not null && DateOnly.ParseExact(raise[0], "yyyy-MM-dd", CultureInfo.InvariantCulture) <= day
            ? decimal.Parse(raise[1], CultureInfo.InvariantCulture)
            : person.Number("amount");
    }

    // What is paid besides hours worked: the salary, what was typed on the run, and the vacation left of someone who leaves.
    private IEnumerable<PayLineAnswer> Others(ReferenceRow person, ReferenceRow staff, DateOnly start, DateOnly end, ReferenceRow run)
    {
        if (person["basis"] == "Salary")
        {
            if (staff.Date("hireDate") > start || staff.Date("terminationDate") < end)
            {
                throw new InvalidOperationException($"The calculator pays whole salaries only, and '{person.Key}' starts or leaves within the period.");
            }

            yield return new PayLineAnswer("SAL", null, null, Round(person.Number("amount") / _rules.Schedule.PeriodsPerYear));
        }

        foreach (var input in _tables["pay-run-inputs"].Where(row => run is not null && row["run"] == run.Key && row["staff"] == person.Key))
        {
            // Hours are only typed for someone whose time sheet is late, and they are 0.
            yield return new PayLineAnswer(input["code"], input.NumberOrNull("hours"), null, input.Number("amount"));
        }

        if (staff.Date("terminationDate") is { } last && last >= start && last <= end && person.Number("vacationHours") - TakenBy(person.Key, last) is > 0m and var hours)
        {
            yield return new PayLineAnswer("PTO", hours, RateOn(person, last), Round(hours * RateOn(person, last)));
        }
    }

    private Dictionary<string, decimal> Deductions(string staff, DateOnly payDate, decimal gross)
    {
        var deductions = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (var item in _tables["pay-items"].Where(row => row["staff"] == staff && row.Date("startsOn") <= payDate))
        {
            var amount = item.NumberOrNull("amount") ?? Round(gross * item.Number("percent") / 100m);

            // An advance stops once it is paid back.
            if (item.NumberOrNull("goal") is { } goal)
            {
                if (item.NumberOrNull("amount") is null)
                {
                    throw new InvalidOperationException($"The calculator knows advances of a fixed amount only, and '{item.Key}' takes a percentage.");
                }

                var before = _tables["pay-runs"].Count(row => row.Date("payDate") < payDate && row.Date("payDate") >= item.Date("startsOn"));

                amount = Math.Min(amount, Math.Max(0m, goal - (before * amount)));
            }

            if (amount > 0m)
            {
                deductions[item["code"]] = amount;
            }
        }

        foreach (var order in _tables["garnishments"].Where(row => row["staff"] == staff && row.Date("startsOn") <= payDate))
        {
            deductions[order["code"]] = order.Number("amount");
        }

        return deductions;
    }

    private static IEnumerable<PayBlock> Blocks(ReferenceRow person, TimesheetAnswer sheet, bool onLeave)
    {
        if (onLeave)
        {
            yield return PayBlock.OnLeave;
        }

        switch (sheet?.Status)
        {
            case "Open":
                yield return PayBlock.TimesheetNotSubmitted;
                break;

            case "Submitted":
                yield return PayBlock.TimesheetNotApproved;
                break;

            case "Rejected":
                yield return PayBlock.TimesheetRejected;
                break;
        }

        if (person["taxId"] is null)
        {
            yield return PayBlock.ProfileNotFinished;
        }

        if (person["bankAccountChange"] is not null)
        {
            yield return PayBlock.BankAccountNotVerified;
        }
    }

    private decimal VacationLeft(ReferenceRow person)
    {
        var today = DateOnly.FromDateTime(_moment);

        return _tables.Find("staff", person.Key).Date("terminationDate") <= today ? 0m : person.Number("vacationHours") - TakenBy(person.Key, today);
    }

    private decimal TakenBy(string staff, DateOnly last)
        => _tables["time-off"]
            .Where(row => row["staff"] == staff && row["type"] == "Vacation" && row["status"] == "Approved")
            .SelectMany(row => Enumerable.Range(0, row.Date("to").Value.DayNumber - row.Date("from").Value.DayNumber + 1).Select(row.Date("from").Value.AddDays))
            .Count(day => day <= last && day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) * _rules.VacationDayHours;
}
