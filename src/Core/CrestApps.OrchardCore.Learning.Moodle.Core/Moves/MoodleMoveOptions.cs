using CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// How moves from Moodle run, bound from <c>CrestApps:Learning:MoodleMove</c>.
/// </summary>
public sealed class MoodleMoveOptions
{
    /// <summary>
    /// Gets or sets how many records are carried and saved together.
    /// </summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>
    /// Gets or sets how long a run works before it lets other background work have its turn.
    /// </summary>
    public TimeSpan TimeSlice { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Gets or sets how many sites of one server may move at the same time. The others wait for their turn.
    /// </summary>
    public int RunsPerServer { get; set; } = 2;

    /// <summary>
    /// Gets or sets how long a server may take over one batch before another server takes the run over.
    /// </summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets the most records that may fail before the share of failed records is looked at.
    /// </summary>
    public int MinimumFailures { get; set; } = 20;

    /// <summary>
    /// Gets or sets the share of records that may fail, from 0 to 1, before the run stops itself.
    /// </summary>
    public double MaximumFailureRate { get; set; } = 0.1;

    /// <summary>
    /// Gets or sets the most course backups one source may hold.
    /// </summary>
    public int MaximumFiles { get; set; } = 500;

    /// <summary>
    /// Gets or sets how long extracted backups stay on this computer after a run last read them.
    /// </summary>
    public TimeSpan WorkspaceLifetime { get; set; } = TimeSpan.FromHours(2);

    /// <summary>
    /// Gets or sets how long uploaded backups and packages are kept after the last run read them, or after they were added.
    /// </summary>
    public TimeSpan FileLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>
    /// Gets or sets how long a page waits for a package that is still being read before it says so.
    /// </summary>
    public TimeSpan PreparationWait { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Gets or sets the most packages of one site.
    /// </summary>
    public int MaximumPackages { get; set; } = 20;

    /// <summary>
    /// Gets or sets how much a package may hold once it is extracted.
    /// </summary>
    public MoodleSitePackageLimits PackageLimits { get; set; } = new();

    /// <summary>
    /// Gets or sets a folder of the server with a folder for each site, named as the site, whose packages can be moved
    /// without uploading them. Only the host's configuration can name it; without it, packages are only uploaded.
    /// </summary>
    public string PackageFolder { get; set; }
}
