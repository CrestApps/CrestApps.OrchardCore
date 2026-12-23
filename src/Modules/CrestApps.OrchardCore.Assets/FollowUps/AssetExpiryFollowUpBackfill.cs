using System.Globalization;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using YesSql;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Schedules the follow-ups of the warranties entered before the Follow-ups feature was turned on, a page of assets a
/// run. An asset that already has its follow-up is left as it is, so running it again changes nothing.
/// </summary>
internal sealed class AssetWarrantyFollowUpsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Assets.WarrantyFollowUps";

    /// <summary>
    /// The number of assets read in one run.
    /// </summary>
    public const int PageSize = 200;

    private readonly ISession _session;
    private readonly AssetStore _assets;
    private readonly AssetExpiryScheduler _scheduler;

    public AssetWarrantyFollowUpsStep(ISession session, AssetStore assets, AssetExpiryScheduler scheduler)
    {
        _session = session;
        _assets = assets;
        _scheduler = scheduler;
    }

    public string Name => StepName;

    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Every asset is read, not only the rows with a warranty end: a row written before the index had that column has none.
        var after = FollowUpBackfillCursor.Read(context);
        var rows = (await _session.QueryIndex<AssetIndex>(index => index.Id > after, collection: AssetsConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(PageSize)
            .ListAsync(cancellationToken)).ToList();

        if (rows.Count > 0)
        {
            foreach (var asset in await _assets.GetAsync(rows.Select(row => row.ItemId).Distinct(StringComparer.Ordinal).ToArray(), cancellationToken))
            {
                if (AssetExpiryScheduler.EndDateOf(asset) is { } endDate)
                {
                    await _scheduler.SyncAsync(AssetsConstants.FollowUpKinds.WarrantyEnding, new RecordRef(AssetsConstants.RecordKind, asset.ItemId), endDate, cancellationToken);
                }
            }

            FollowUpBackfillCursor.Write(context, rows[^1].Id);
        }

        return rows.Count < PageSize;
    }
}

/// <summary>
/// Schedules the follow-ups of the software licenses entered before the Follow-ups feature was turned on, a page a run.
/// </summary>
internal sealed class SoftwareLicenseFollowUpsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Assets.SoftwareLicenseFollowUps";

    /// <summary>
    /// The number of licenses read in one run.
    /// </summary>
    public const int PageSize = 200;

    private readonly ISession _session;
    private readonly SoftwareLicenseStore _licenses;
    private readonly AssetExpiryScheduler _scheduler;

    public SoftwareLicenseFollowUpsStep(ISession session, SoftwareLicenseStore licenses, AssetExpiryScheduler scheduler)
    {
        _session = session;
        _licenses = licenses;
        _scheduler = scheduler;
    }

    public string Name => StepName;

    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var after = FollowUpBackfillCursor.Read(context);
        var rows = (await _session.QueryIndex<SoftwareLicenseIndex>(index => index.Id > after && index.ExpiresDay != null, collection: AssetsConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(PageSize)
            .ListAsync(cancellationToken)).ToList();

        if (rows.Count > 0)
        {
            foreach (var license in await _licenses.GetAsync(rows.Select(row => row.ItemId).Distinct(StringComparer.Ordinal).ToArray(), cancellationToken))
            {
                if (license.ExpiresOn is { } expiresOn)
                {
                    await _scheduler.SyncAsync(AssetsConstants.FollowUpKinds.SoftwareLicenseExpiring, new RecordRef(AssetsConstants.SoftwareLicenseRecordKind, license.ItemId), expiresOn, cancellationToken);
                }
            }

            FollowUpBackfillCursor.Write(context, rows[^1].Id);
        }

        return rows.Count < PageSize;
    }
}

/// <summary>
/// Keeps the last index row a step handled in its cursor.
/// </summary>
internal static class FollowUpBackfillCursor
{
    public static long Read(ResumableStepContext context)
        => long.TryParse(context.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var after) ? after : 0;

    public static void Write(ResumableStepContext context, long last)
        => context.Cursor = last.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// Asks for <see cref="AssetWarrantyFollowUpsStep"/> the first time Assets and Follow-ups are on together.
/// </summary>
internal sealed class AssetWarrantyFollowUpsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public AssetWarrantyFollowUpsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(AssetWarrantyFollowUpsStep.StepName);

        return 1;
    }
}

/// <summary>
/// Asks for <see cref="SoftwareLicenseFollowUpsStep"/> the first time Software Licenses and Follow-ups are on together.
/// </summary>
internal sealed class SoftwareLicenseFollowUpsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public SoftwareLicenseFollowUpsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(SoftwareLicenseFollowUpsStep.StepName);

        return 1;
    }
}
