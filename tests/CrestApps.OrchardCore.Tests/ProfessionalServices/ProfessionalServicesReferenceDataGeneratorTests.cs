using CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;
using System.Security.Cryptography;
using System.Text.Json;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// Guards the professional services reference data generator of <c>tests/CrestApps.OrchardCore.Benchmarks</c> (plan section 23, decision
/// D-26): the same size and seed always give the same records, the data set scales by a factor, and every reference
/// points at a record of the same data set, so benchmarks of different work packages measure the same data.
/// </summary>
public sealed class ProfessionalServicesReferenceDataGeneratorTests
{
    private const double SmokeScale = 0.01;

    [Fact]
    public void Reference_HasThePlanCounts()
    {
        // Arrange
        var size = ProfessionalServicesReferenceDataSize.Reference;

        // Act
        var counts = new[] { size.Staff, size.Accounts, size.Tickets, size.TimeEntries, size.Projects, size.Tasks, size.LargestProjectTasks };

        // Assert
        Assert.Equal(new[] { 50, 2_000, 500_000, 2_000_000, 300, 100_000, 2_000 }, counts);
    }

    [Fact]
    public void Scale_OnePercent_ShrinksEveryCountAndKeepsAtLeastOne()
    {
        // Arrange
        var generator = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale);

        // Act
        var counts = new[]
        {
            generator.Staff().Count(),
            generator.Accounts().Count(),
            generator.Tickets().Count(),
            generator.TimeEntries().Count(),
            generator.Projects().Count(),
            generator.Tasks().Count(),
            generator.GetProject(0).TaskCount,
        };

        // Assert
        Assert.Equal(new[] { 1, 20, 5_000, 20_000, 3, 1_000, 20 }, counts);
    }

    [Fact]
    public void Scale_ZeroOrNegative_Throws()
    {
        // Arrange
        var size = ProfessionalServicesReferenceDataSize.Reference;

        // Act and Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => size.Scale(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => size.Scale(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => size.Scale(double.NaN));
    }

    [Fact]
    public void SameSizeAndSeed_GiveIdenticalDataSets()
    {
        // Arrange
        var first = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale);
        var second = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale);

        // Act
        var firstFingerprint = Fingerprint(first);
        var secondFingerprint = Fingerprint(second);

        // Assert
        Assert.Equal(firstFingerprint, secondFingerprint);
    }

    [Fact]
    public void DifferentSeeds_GiveDifferentDataSets()
    {
        // Arrange
        var first = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale, seed: 1);
        var second = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale, seed: 2);

        // Act
        var firstFingerprint = Fingerprint(first);
        var secondFingerprint = Fingerprint(second);

        // Assert
        Assert.NotEqual(firstFingerprint, secondFingerprint);
    }

    [Fact]
    public void RandomAccess_MatchesTheStream()
    {
        // Arrange
        var generator = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale);

        // Act
        var tickets = generator.Tickets().ToList();
        var entries = generator.TimeEntries().ToList();
        var tasks = generator.Tasks().ToList();

        // Assert
        Assert.Equal(tickets[1234], generator.GetTicket(1234));
        Assert.Equal(entries[19_999], generator.GetTimeEntry(19_999));
        Assert.Equal(tasks[500].Id, generator.GetTask(500).Id);
        Assert.Equal(tasks[500].PredecessorTaskIds, generator.GetTask(500).PredecessorTaskIds);
    }

    [Fact]
    public void Identifiers_AreStableAndUnique()
    {
        // Arrange
        var generator = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale);

        // Act
        var ticketIds = generator.Tickets().Select(ticket => ticket.Id).ToList();

        // Assert
        Assert.Equal("staff-0001", generator.GetStaff(0).Id);
        Assert.Equal("acc-00020", generator.GetAccount(19).Id);
        Assert.Equal("tkt-0000001", ticketIds[0]);
        Assert.Equal("te-00020000", generator.GetTimeEntry(19_999).Id);
        Assert.Equal("prj-0003", generator.GetProject(2).Id);
        Assert.Equal("task-0001000", generator.GetTask(999).Id);
        Assert.Equal(ticketIds.Count, ticketIds.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EveryReference_PointsAtARecordOfTheSameDataSet()
    {
        // Arrange
        var generator = ProfessionalServicesReferenceDataGenerator.Create(SmokeScale);
        var staff = generator.Staff().Select(member => member.Id).ToHashSet(StringComparer.Ordinal);
        var accounts = generator.Accounts().Select(account => account.Id).ToHashSet(StringComparer.Ordinal);
        var tickets = generator.Tickets().ToDictionary(ticket => ticket.Id, StringComparer.Ordinal);
        var projects = generator.Projects().ToDictionary(project => project.Id, StringComparer.Ordinal);
        var tasks = generator.Tasks().ToDictionary(task => task.Id, StringComparer.Ordinal);

        // Act
        var problems = new List<string>();

        foreach (var ticket in tickets.Values)
        {
            Check(accounts.Contains(ticket.AccountId), $"{ticket.Id}: unknown account {ticket.AccountId}");
            Check(ticket.AssigneeStaffId is null || staff.Contains(ticket.AssigneeStaffId), $"{ticket.Id}: unknown assignee");
            Check(ticket.CreatedUtc < ProfessionalServicesReferenceDataGenerator.AnchorUtc, $"{ticket.Id}: created after the anchor");
            Check(ticket.ClosedUtc is null || ticket.ClosedUtc >= ticket.CreatedUtc, $"{ticket.Id}: closed before it was created");
        }

        foreach (var entry in generator.TimeEntries())
        {
            Check(staff.Contains(entry.StaffId), $"{entry.Id}: unknown staff");
            Check(entry.Minutes > 0 && entry.Minutes % 15 == 0, $"{entry.Id}: minutes {entry.Minutes}");
            Check(entry.StartUtc < ProfessionalServicesReferenceDataGenerator.AnchorUtc, $"{entry.Id}: starts after the anchor");

            if (entry.SubjectKind == "Ticket")
            {
                Check(tickets.TryGetValue(entry.SubjectId, out var ticket) && ticket.AccountId == entry.AccountId, $"{entry.Id}: ticket or account mismatch");
            }
            else
            {
                Check(tasks.TryGetValue(entry.SubjectId, out var task) && projects[task.ProjectId].AccountId == entry.AccountId, $"{entry.Id}: task or account mismatch");
            }
        }

        var nextTask = 0;

        foreach (var project in projects.Values.OrderBy(project => project.Index))
        {
            Check(project.FirstTaskIndex == nextTask, $"{project.Id}: tasks do not follow the previous project's");
            nextTask += project.TaskCount;

            foreach (var task in generator.TasksOf(project))
            {
                Check(task.ProjectId == project.Id && staff.Contains(task.AssigneeStaffId), $"{task.Id}: wrong project or assignee");

                foreach (var predecessorId in task.PredecessorTaskIds)
                {
                    var predecessor = tasks[predecessorId];
                    Check(predecessor.ProjectId == task.ProjectId && predecessor.Index < task.Index, $"{task.Id}: predecessor {predecessorId} is not an earlier task of its project");
                }
            }
        }

        Check(nextTask == generator.Size.Tasks, "The projects do not hold every task.");

        // Assert
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));

        void Check(bool condition, string problem)
        {
            if (!condition)
            {
                problems.Add(problem);
            }
        }
    }

    [Fact]
    public void ProjectIndexOfTask_MatchesTheProjectsTaskRanges()
    {
        // Arrange
        var generator = new ProfessionalServicesReferenceDataGenerator(ProfessionalServicesReferenceDataSize.Reference with { Projects = 7, Tasks = 103, LargestProjectTasks = 40 });

        // Act
        var owners = generator.Projects()
            .SelectMany(project => Enumerable.Range(project.FirstTaskIndex, project.TaskCount).Select(task => (Task: task, Project: project.Index)))
            .ToList();

        // Assert
        Assert.Equal(103, owners.Count);
        Assert.All(owners, owner => Assert.Equal(owner.Project, generator.ProjectIndexOfTask(owner.Task)));
        Assert.Equal(40, generator.GetProject(0).TaskCount);
        Assert.Equal(new[] { 11, 11, 11, 10, 10, 10 }, generator.Projects().Skip(1).Select(project => project.TaskCount));
    }

    private static string Fingerprint(ProfessionalServicesReferenceDataGenerator generator)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        Append(hash, generator.Staff());
        Append(hash, generator.Accounts());
        Append(hash, generator.Tickets());
        Append(hash, generator.TimeEntries());
        Append(hash, generator.Projects());
        Append(hash, generator.Tasks());

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void Append<T>(IncrementalHash hash, IEnumerable<T> records)
    {
        foreach (var record in records)
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(record));
        }
    }
}
