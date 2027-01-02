namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// The number of records of each kind in a generated data set. <see cref="Reference"/> is the reference data set of the
/// Professional services plan, section 23 (decision D-26); <see cref="Scale(double)"/> shrinks it for smoke runs, and a benchmark that
/// needs another shape (200 people for the resource board, for example) sets one count with a <c>with</c> expression.
/// </summary>
public sealed record ProfessionalServicesReferenceDataSize
{
    /// <summary>
    /// The reference data set: 50 staff, 2,000 accounts, 500,000 tickets, 2,000,000 time entries, 300 projects with
    /// 100,000 tasks, the largest project holding 2,000 of them.
    /// </summary>
    public static ProfessionalServicesReferenceDataSize Reference { get; } = new()
    {
        Staff = 50,
        Accounts = 2_000,
        Tickets = 500_000,
        TimeEntries = 2_000_000,
        Projects = 300,
        Tasks = 100_000,
        LargestProjectTasks = 2_000,
    };

    /// <summary>
    /// Gets the number of staff members.
    /// </summary>
    public int Staff { get; init; }

    /// <summary>
    /// Gets the number of customer accounts.
    /// </summary>
    public int Accounts { get; init; }

    /// <summary>
    /// Gets the number of tickets.
    /// </summary>
    public int Tickets { get; init; }

    /// <summary>
    /// Gets the number of time entries, on tickets and project tasks.
    /// </summary>
    public int TimeEntries { get; init; }

    /// <summary>
    /// Gets the number of projects.
    /// </summary>
    public int Projects { get; init; }

    /// <summary>
    /// Gets the number of project tasks across all projects.
    /// </summary>
    public int Tasks { get; init; }

    /// <summary>
    /// Gets the number of tasks of the first project (<c>prj-0001</c>), the project the recalculation budget runs on.
    /// The other tasks are spread evenly over the other projects.
    /// </summary>
    public int LargestProjectTasks { get; init; }

    /// <summary>
    /// Returns this size with every count multiplied by <paramref name="factor"/>, rounded up, and at least one
    /// record of each kind. <c>Reference.Scale(0.01)</c> is the smoke data set.
    /// </summary>
    /// <param name="factor">The multiplier, greater than zero; 1 keeps the size.</param>
    public ProfessionalServicesReferenceDataSize Scale(double factor)
    {
        if (!(factor > 0) || double.IsInfinity(factor))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "The scale factor must be a finite number greater than zero.");
        }

        var projects = ScaleCount(Projects, factor);
        var tasks = Math.Max(ScaleCount(Tasks, factor), projects);

        return new ProfessionalServicesReferenceDataSize
        {
            Staff = ScaleCount(Staff, factor),
            Accounts = ScaleCount(Accounts, factor),
            Tickets = ScaleCount(Tickets, factor),
            TimeEntries = ScaleCount(TimeEntries, factor),
            Projects = projects,
            Tasks = tasks,
            LargestProjectTasks = Math.Min(ScaleCount(LargestProjectTasks, factor), tasks - (projects - 1)),
        };
    }

    /// <summary>
    /// Throws when a count is not positive or the projects cannot hold their tasks.
    /// </summary>
    public void Validate()
    {
        if (Staff < 1 || Accounts < 1 || Tickets < 1 || TimeEntries < 1 || Projects < 1 || Tasks < 1 || LargestProjectTasks < 1)
        {
            throw new InvalidOperationException("Every record count of the data set must be at least one.");
        }

        if (Tasks < Projects || LargestProjectTasks > Tasks - (Projects - 1))
        {
            throw new InvalidOperationException("Every project needs at least one task, so the largest project can hold at most Tasks - (Projects - 1) tasks.");
        }
    }

    // The small epsilon keeps a product such as 300 * 0.01 = 3.0000000000000004 from rounding up to 4.
    private static int ScaleCount(int count, double factor)
        => (int)Math.Max(1, Math.Min(int.MaxValue, Math.Ceiling((count * factor) - 1e-9)));
}
