using CrestApps.OrchardCore.Core.Security;
using CrestApps.Core;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Core.Indexes;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Workforce.Core.Services;

/// <summary>
/// Gives every worker whose feed secret was stored before secrets were hashed its hash and its protected copy. The plain
/// secret is kept for one release, so the previous release still opens the feed if it is rolled back. The portal's
/// migration asks for it, and it does nothing to a worker that has its hash. A worker it misses is upgraded when it moves
/// to the Staff collection or when its feed address is shown. Until then its feed address opens as before.
/// </summary>
public sealed class WorkerFeedTokenBackfill : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Workforce.WorkerFeedTokens";

    private readonly ISession _session;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkerFeedTokenBackfill"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="logger">The logger a worker that can't be upgraded is logged to.</param>
    public WorkerFeedTokenBackfill(ISession session, IDataProtectionProvider dataProtectionProvider, ILogger<WorkerFeedTokenBackfill> logger)
    {
        _session = session;
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how many workers one run visits.
    /// </summary>
    internal int BatchSize { get; init; } = CatalogIndexBackfill.DefaultBatchSize;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<StaffMember, StaffMemberIndex>(
            _session,
            StaffConstants.CollectionName,
            context,
            worker => Upgrade(worker, _dataProtectionProvider),
            _logger,
            batchSize: BatchSize,
            cancellationToken: cancellationToken);

    /// <summary>
    /// Gives a worker whose feed secret is stored in plain text its hash and its protected copy.
    /// </summary>
    /// <param name="worker">The worker.</param>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <returns>Whether the worker changed and needs saving.</returns>
    public static bool Upgrade(StaffMember worker, IDataProtectionProvider dataProtectionProvider)
    {
        ArgumentNullException.ThrowIfNull(worker);
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);

        if (!worker.TryGet<WorkerPortalSettings>(out var settings) ||
            string.IsNullOrEmpty(settings.FeedToken) ||
            !string.IsNullOrEmpty(settings.FeedTokenHash))
        {
            return false;
        }

        settings.FeedTokenHash = PortalSecrets.Hash(settings.FeedToken);
        settings.ProtectedFeedToken = dataProtectionProvider.ProtectSetting(DefaultWorkerFeedService.ProtectionPurpose, settings.FeedToken);
        worker.Put(settings);

        return true;
    }
}
