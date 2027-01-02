using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.WorkQueues;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Says for each row of the list of child tenants how its backups stand. All rows of a page share one query.
/// </summary>
internal sealed class ChildTenantBackupConsole
{
    private static readonly TimeSpan _patience = TimeSpan.FromHours(6);

    private readonly SiteBackupRecords _records;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private ILookup<string, SiteBackupIndex> _entries;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantBackupConsole"/> class.
    /// </summary>
    /// <param name="records">The records of the backups.</param>
    /// <param name="siteService">The settings.</param>
    /// <param name="clock">The clock.</param>
    public ChildTenantBackupConsole(SiteBackupRecords records, ISiteService siteService, IClock clock)
    {
        _records = records;
        _siteService = siteService;
        _clock = clock;
    }

    /// <summary>
    /// Describes the backups of a child tenant.
    /// </summary>
    /// <param name="child">The child tenant.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How they stand, or <see langword="null"/> when there is no site to back up.</returns>
    public async Task<ChildTenantBackupViewModel> DescribeAsync(ChildTenantInfo child, CancellationToken cancellationToken = default)
    {
        if (ChildTenantBackupSubjects.Describe(child) is not { } subject)
        {
            return null;
        }

        _entries ??= await _records.ListIndexAsync(cancellationToken: cancellationToken);

        var backups = _entries[subject.SiteId].ToList();
        var newest = backups.Where(entry => entry.Status == LeasedWorkItemStatus.Completed).MaxBy(entry => entry.TakenUtc);
        var plan = SiteBackupPlan.For(await _siteService.GetSettingsAsync<SiteBackupSettings>(), subject);
        var since = newest?.CreatedUtc ?? child.Entry.CreatedUtc;

        return new ChildTenantBackupViewModel
        {
            SiteId = subject.SiteId,
            NewestUtc = newest?.TakenUtc,
            HasFailed = backups.Exists(entry => entry.Status == LeasedWorkItemStatus.DeadLettered && (newest is null || entry.CreatedUtc > newest.CreatedUtc)),
            IsOverdue = plan.Every is { } every && since < _clock.UtcNow - every - _patience,
        };
    }
}
