using System.Globalization;

namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// Generates the professional services reference data set of plan section 23 (decision D-26): staff, accounts, tickets, time entries,
/// projects and project tasks, as plain records that the benchmarks of later work packages map onto their real records.
/// </summary>
/// <remarks>
/// <para>
/// The data set is a pure function of the <see cref="Size"/> and the <see cref="Seed"/>: every record is computed from
/// the seed, its kind and its index alone, so the same inputs give the same records on every machine and .NET version,
/// any record can be read on its own (<see cref="GetTicket(int)"/>), and the enumerations stream records without holding
/// the data set in memory. Identifiers are stable and readable (<c>tkt-0000001</c>). Times fall in the two years before
/// <see cref="AnchorUtc"/>, the fixed clock of the professional services unit tests.
/// </para>
/// <para>
/// References between records always point at records of the same data set, so a scaled data set
/// (<c>Create(0.01)</c>) is complete on its own; which account a ticket belongs to depends on the size, so compare
/// records only between generators of the same size and seed.
/// </para>
/// </remarks>
public sealed class ProfessionalServicesReferenceDataGenerator
{
    /// <summary>
    /// The default seed (the date of the professional services unit tests' fixed clock).
    /// </summary>
    public const int DefaultSeed = 20261116;

    /// <summary>
    /// The number of days of history before <see cref="AnchorUtc"/> that tickets and projects are spread over.
    /// </summary>
    public const int HistoryDays = 730;

    private const int StaffKind = 1;
    private const int AccountKind = 2;
    private const int TicketKind = 3;
    private const int TimeEntryKind = 4;
    private const int ProjectKind = 5;
    private const int TaskKind = 6;
    private const int TeamCount = 5;
    private const int MinutesPerDay = 24 * 60;

    private static readonly int[] _timeZoneWeights = [50, 20, 10, 15, 5];
    private static readonly int[] _deskWeights = [70, 10, 10, 10];
    private static readonly int[] _priorityWeights = [20, 55, 20, 5];
    private static readonly int[] _ticketStageWeights = [60, 20, 10, 10];
    private static readonly int[] _taskStageWeights = [50, 20, 0, 30];

    private static readonly string[] _firstNames =
    [
        "Alex", "Blake", "Casey", "Dana", "Eli", "Frankie", "Gray", "Harper", "Indra", "Jordan",
        "Kai", "Lee", "Morgan", "Noor", "Oakley", "Parker", "Quinn", "Riley", "Sam", "Taylor",
    ];

    private static readonly string[] _lastNames =
    [
        "Abbott", "Baker", "Carver", "Dalton", "Ellis", "Fischer", "Garcia", "Hughes", "Iyer", "Jensen",
        "Kowalski", "Lambert", "Moreau", "Nakamura", "Okafor", "Patel", "Quintero", "Rossi", "Silva", "Tanaka",
    ];

    private static readonly string[] _ticketProblems =
    [
        "Cannot access", "Slow", "Error on", "Request for", "Reset", "Install", "Update", "Configure", "Replace", "Review",
    ];

    private static readonly string[] _ticketObjects =
    [
        "e-mail", "printer", "VPN", "laptop", "password", "shared drive", "phone", "backup", "firewall", "license",
    ];

    private static readonly string[] _taskVerbs =
    [
        "Plan", "Design", "Build", "Configure", "Migrate", "Test", "Document", "Train", "Deploy", "Review",
    ];

    private readonly int _accountGoldCount;
    private readonly int _accountSilverCount;
    private readonly int _otherProjectTasks;
    private readonly int _otherProjectExtra;

    /// <summary>
    /// Creates a generator for the given size and seed.
    /// </summary>
    /// <param name="size">The record counts; <see cref="ProfessionalServicesReferenceDataSize.Reference"/> when <see langword="null"/>.</param>
    /// <param name="seed">The seed; the same size and seed always give the same data set.</param>
    public ProfessionalServicesReferenceDataGenerator(ProfessionalServicesReferenceDataSize size = null, int seed = DefaultSeed)
    {
        Size = size ?? ProfessionalServicesReferenceDataSize.Reference;
        Size.Validate();
        Seed = seed;

        _accountGoldCount = (int)Math.Ceiling(Size.Accounts * 0.05);
        _accountSilverCount = (int)Math.Ceiling(Size.Accounts * 0.25) - _accountGoldCount;

        if (Size.Projects > 1)
        {
            var rest = Size.Tasks - Size.LargestProjectTasks;
            _otherProjectTasks = rest / (Size.Projects - 1);
            _otherProjectExtra = rest % (Size.Projects - 1);
        }
    }

    /// <summary>
    /// Gets the instant the data set ends at: Monday 16 November 2026, noon in New York (17:00 UTC).
    /// </summary>
    public static DateTime AnchorUtc { get; } = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Gets the record counts.
    /// </summary>
    public ProfessionalServicesReferenceDataSize Size { get; }

    /// <summary>
    /// Gets the seed.
    /// </summary>
    public int Seed { get; }

    /// <summary>
    /// Creates a generator for the reference data set multiplied by <paramref name="scale"/>.
    /// </summary>
    /// <param name="scale">The scale factor: 1 for the reference data set, 0.01 for a smoke run.</param>
    /// <param name="seed">The seed.</param>
    public static ProfessionalServicesReferenceDataGenerator Create(double scale = 1, int seed = DefaultSeed)
        => new(ProfessionalServicesReferenceDataSize.Reference.Scale(scale), seed);

    /// <summary>
    /// Returns the stable identifier of the staff member at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    public static string StaffId(int index) => FormatId("staff-", index, 4);

    /// <summary>
    /// Returns the stable identifier of the account at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    public static string AccountId(int index) => FormatId("acc-", index, 5);

    /// <summary>
    /// Returns the stable identifier of the ticket at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    public static string TicketId(int index) => FormatId("tkt-", index, 7);

    /// <summary>
    /// Returns the stable identifier of the time entry at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    public static string TimeEntryId(int index) => FormatId("te-", index, 8);

    /// <summary>
    /// Returns the stable identifier of the project at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    public static string ProjectId(int index) => FormatId("prj-", index, 4);

    /// <summary>
    /// Returns the stable identifier of the project task at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    public static string TaskId(int index) => FormatId("task-", index, 7);

    /// <summary>
    /// Streams every staff member in index order.
    /// </summary>
    public IEnumerable<GeneratedStaff> Staff() => Enumerate(Size.Staff, GetStaff);

    /// <summary>
    /// Streams every account in index order.
    /// </summary>
    public IEnumerable<GeneratedAccount> Accounts() => Enumerate(Size.Accounts, GetAccount);

    /// <summary>
    /// Streams every ticket in index (creation) order.
    /// </summary>
    public IEnumerable<GeneratedTicket> Tickets() => Enumerate(Size.Tickets, GetTicket);

    /// <summary>
    /// Streams every time entry in index order.
    /// </summary>
    public IEnumerable<GeneratedTimeEntry> TimeEntries() => Enumerate(Size.TimeEntries, GetTimeEntry);

    /// <summary>
    /// Streams every project in index order.
    /// </summary>
    public IEnumerable<GeneratedProject> Projects() => Enumerate(Size.Projects, GetProject);

    /// <summary>
    /// Streams every project task in index order; the tasks of one project are contiguous.
    /// </summary>
    public IEnumerable<GeneratedProjectTask> Tasks() => Enumerate(Size.Tasks, GetTask);

    /// <summary>
    /// Streams the tasks of one project in sequence order.
    /// </summary>
    /// <param name="project">The project, from this generator.</param>
    public IEnumerable<GeneratedProjectTask> TasksOf(GeneratedProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        for (var i = 0; i < project.TaskCount; i++)
        {
            yield return GetTask(project.FirstTaskIndex + i);
        }
    }

    /// <summary>
    /// Returns the staff member at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index, below <see cref="ProfessionalServicesReferenceDataSize.Staff"/>.</param>
    public GeneratedStaff GetStaff(int index)
    {
        CheckIndex(index, Size.Staff);
        var random = DeterministicRandom.ForRecord(Seed, StaffKind, index);

        return new GeneratedStaff
        {
            Index = index,
            Id = StaffId(index),
            UserName = FormatId("staff", index, 4),
            DisplayName = random.Pick(_firstNames) + " " + random.Pick(_lastNames),
            WorkRoleId = random.Pick(ProfessionalServicesReferenceVocabulary.WorkRoles),
            TeamId = FormatId("team-", index % Math.Min(TeamCount, Size.Staff), 1),
            TimeZoneId = PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.TimeZones, _timeZoneWeights),
            ContractMinutesPerDay = random.Chance(90) ? 480 : 240,
        };
    }

    /// <summary>
    /// Returns the account at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index, below <see cref="ProfessionalServicesReferenceDataSize.Accounts"/>.</param>
    public GeneratedAccount GetAccount(int index)
    {
        CheckIndex(index, Size.Accounts);
        var random = DeterministicRandom.ForRecord(Seed, AccountKind, index);
        var tier = index < _accountGoldCount ? 0 : index < _accountGoldCount + _accountSilverCount ? 1 : 2;

        return new GeneratedAccount
        {
            Index = index,
            Id = AccountId(index),
            Name = FormatId("Account ", index, 5),
            Tier = ProfessionalServicesReferenceVocabulary.AccountTiers[tier],
            OwnerStaffId = StaffId(random.Next(Size.Staff)),
            TimeZoneId = PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.TimeZones, _timeZoneWeights),
            CreatedUtc = AnchorUtc.AddDays(-HistoryDays - random.Next(1, 1_000)).AddMinutes(random.Next(MinutesPerDay)),
        };
    }

    /// <summary>
    /// Returns the ticket at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index, below <see cref="ProfessionalServicesReferenceDataSize.Tickets"/>.</param>
    public GeneratedTicket GetTicket(int index)
    {
        CheckIndex(index, Size.Tickets);
        var random = DeterministicRandom.ForRecord(Seed, TicketKind, index);

        // Tickets are spread evenly over the history in number order, each at a random minute of its slot.
        var historyMinutes = (long)HistoryDays * MinutesPerDay;
        var slotStart = historyMinutes * index / Size.Tickets;
        var slotEnd = historyMinutes * (index + 1) / Size.Tickets;
        var createdMinute = slotStart + random.Next((int)Math.Max(1, slotEnd - slotStart));
        var created = AnchorUtc.AddMinutes(createdMinute - historyMinutes);
        var ageDays = (AnchorUtc - created).TotalDays;

        var status = ageDays > 30
            ? (random.Chance(97) ? "Closed" : random.Chance(50) ? "Resolved" : "Waiting")
            : PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.TicketStatuses, [15, 30, 15, 15, 25]);

        DateTime? closed = null;

        if (status is "Resolved" or "Closed")
        {
            var openMinutes = random.Next(60, 14 * MinutesPerDay);
            var latest = (AnchorUtc - created).TotalMinutes - 1;
            closed = created.AddMinutes(Math.Max(1, Math.Min(openMinutes, latest)));
        }

        return new GeneratedTicket
        {
            Index = index,
            Id = TicketId(index),
            Number = index + 1,
            AccountId = AccountId(random.NextSkewed(Size.Accounts)),
            DeskId = PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.Desks, _deskWeights),
            AssigneeStaffId = random.Chance(95) ? StaffId(random.NextSkewed(Size.Staff)) : null,
            Title = random.Pick(_ticketProblems) + " " + random.Pick(_ticketObjects),
            Status = status,
            Priority = PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.TicketPriorities, _priorityWeights),
            CreatedUtc = created,
            ClosedUtc = closed,
        };
    }

    /// <summary>
    /// Returns the time entry at <paramref name="index"/>. Four in five entries are on tickets, the rest on project tasks.
    /// </summary>
    /// <param name="index">The zero-based index, below <see cref="ProfessionalServicesReferenceDataSize.TimeEntries"/>.</param>
    public GeneratedTimeEntry GetTimeEntry(int index)
    {
        CheckIndex(index, Size.TimeEntries);
        var random = DeterministicRandom.ForRecord(Seed, TimeEntryKind, index);

        string staffId;
        string accountId;
        string subjectKind;
        string subjectId;
        string stageId;
        DateTime windowStart;
        DateTime windowEnd;

        if (random.Chance(80))
        {
            var ticket = GetTicket(random.Next(Size.Tickets));
            subjectKind = "Ticket";
            subjectId = ticket.Id;
            accountId = ticket.AccountId;
            staffId = ticket.AssigneeStaffId is not null && random.Chance(85) ? ticket.AssigneeStaffId : StaffId(random.Next(Size.Staff));
            stageId = PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.Stages, _ticketStageWeights);
            windowStart = ticket.CreatedUtc;
            windowEnd = ticket.ClosedUtc ?? AnchorUtc;
        }
        else
        {
            var task = GetTask(random.Next(Size.Tasks));
            var project = GetProject(ProjectIndexOfTask(task.Index));
            subjectKind = "ProjectTask";
            subjectId = task.Id;
            accountId = project.AccountId;
            staffId = random.Chance(85) ? task.AssigneeStaffId : StaffId(random.Next(Size.Staff));
            stageId = PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.Stages, _taskStageWeights);
            windowStart = project.StartDate.ToDateTime(new TimeOnly(14, 0), DateTimeKind.Utc);
            windowEnd = Min(windowStart.AddDays(180), AnchorUtc);
        }

        var windowMinutes = (int)Math.Max(1, (windowEnd - windowStart).TotalMinutes);
        var start = windowStart.AddMinutes(random.Next(windowMinutes) / 15 * 15);
        var ageDays = (AnchorUtc - start).TotalDays;

        return new GeneratedTimeEntry
        {
            Index = index,
            Id = TimeEntryId(index),
            StaffId = staffId,
            AccountId = accountId,
            SubjectKind = subjectKind,
            SubjectId = subjectId,
            StageId = stageId,
            Status = ageDays > 14 ? "Approved" : ageDays > 7 ? "Submitted" : "Draft",
            StartUtc = start,
            Minutes = 15 * random.Next(1, 17),
        };
    }

    /// <summary>
    /// Returns the project at <paramref name="index"/>. The first project holds
    /// <see cref="ProfessionalServicesReferenceDataSize.LargestProjectTasks"/> tasks; the others share the rest evenly.
    /// </summary>
    /// <param name="index">The zero-based index, below <see cref="ProfessionalServicesReferenceDataSize.Projects"/>.</param>
    public GeneratedProject GetProject(int index)
    {
        CheckIndex(index, Size.Projects);
        var random = DeterministicRandom.ForRecord(Seed, ProjectKind, index);
        var (firstTask, taskCount) = TaskRangeOfProject(index);
        var anchorDate = DateOnly.FromDateTime(AnchorUtc);
        var startDate = anchorDate.AddDays(-random.Next(1, HistoryDays));
        var ageDays = anchorDate.DayNumber - startDate.DayNumber;

        var status = ageDays > 365
            ? (random.Chance(80) ? "Completed" : "Active")
            : PickWeighted(ref random, ProfessionalServicesReferenceVocabulary.ProjectStatuses, [5, 85, 10, 0]);

        return new GeneratedProject
        {
            Index = index,
            Id = ProjectId(index),
            Name = FormatId("Project ", index, 4),
            AccountId = AccountId(random.NextSkewed(Size.Accounts)),
            ManagerStaffId = StaffId(random.Next(Size.Staff)),
            Status = status,
            StartDate = startDate,
            FirstTaskIndex = firstTask,
            TaskCount = taskCount,
        };
    }

    /// <summary>
    /// Returns the project task at <paramref name="index"/>.
    /// </summary>
    /// <param name="index">The zero-based index, below <see cref="ProfessionalServicesReferenceDataSize.Tasks"/>.</param>
    public GeneratedProjectTask GetTask(int index)
    {
        CheckIndex(index, Size.Tasks);
        var random = DeterministicRandom.ForRecord(Seed, TaskKind, index);
        var projectIndex = ProjectIndexOfTask(index);
        var (firstTask, _) = TaskRangeOfProject(projectIndex);
        var sequence = index - firstTask;
        var predecessors = new List<string>(2);

        if (sequence > 0 && random.Chance(70))
        {
            predecessors.Add(TaskId(index - 1));
        }

        if (sequence > 1 && random.Chance(25))
        {
            // One more predecessor among the up to 20 tasks before the previous one.
            var earliest = Math.Max(firstTask, index - 21);
            predecessors.Add(TaskId(random.Next(earliest, index - 1)));
        }

        return new GeneratedProjectTask
        {
            Index = index,
            Id = TaskId(index),
            ProjectId = ProjectId(projectIndex),
            Sequence = sequence,
            Name = random.Pick(_taskVerbs) + FormatId(" step ", sequence, 1),
            AssigneeStaffId = StaffId(random.Next(Size.Staff)),
            DurationMinutes = 60 * random.Next(1, 41),
            PredecessorTaskIds = predecessors,
        };
    }

    /// <summary>
    /// Returns the index of the project that owns the task at <paramref name="taskIndex"/>.
    /// </summary>
    /// <param name="taskIndex">The zero-based task index.</param>
    public int ProjectIndexOfTask(int taskIndex)
    {
        CheckIndex(taskIndex, Size.Tasks);

        if (Size.Projects == 1 || taskIndex < Size.LargestProjectTasks)
        {
            return 0;
        }

        var offset = taskIndex - Size.LargestProjectTasks;
        var biggerProjectsTasks = _otherProjectExtra * (_otherProjectTasks + 1);

        return offset < biggerProjectsTasks
            ? 1 + (offset / (_otherProjectTasks + 1))
            : 1 + _otherProjectExtra + ((offset - biggerProjectsTasks) / _otherProjectTasks);
    }

    private (int FirstTask, int TaskCount) TaskRangeOfProject(int projectIndex)
    {
        if (Size.Projects == 1)
        {
            return (0, Size.Tasks);
        }

        if (projectIndex == 0)
        {
            return (0, Size.LargestProjectTasks);
        }

        var other = projectIndex - 1;
        var first = Size.LargestProjectTasks + (other * _otherProjectTasks) + Math.Min(other, _otherProjectExtra);

        return (first, _otherProjectTasks + (other < _otherProjectExtra ? 1 : 0));
    }

    private static IEnumerable<T> Enumerate<T>(int count, Func<int, T> factory)
    {
        for (var i = 0; i < count; i++)
        {
            yield return factory(i);
        }
    }

    private static string PickWeighted(ref DeterministicRandom random, IReadOnlyList<string> items, int[] weights)
    {
        var total = 0;

        foreach (var weight in weights)
        {
            total += weight;
        }

        var draw = random.Next(total);

        for (var i = 0; i < weights.Length; i++)
        {
            draw -= weights[i];

            if (draw < 0)
            {
                return items[i];
            }
        }

        return items[^1];
    }

    private static DateTime Min(DateTime first, DateTime second)
        => first <= second ? first : second;

    private static string FormatId(string prefix, int index, int width)
        => prefix + (index + 1).ToString("D" + width.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static void CheckIndex(int index, int count)
    {
        if ((uint)index >= (uint)count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"The index must be at least 0 and below {count}.");
        }
    }
}
