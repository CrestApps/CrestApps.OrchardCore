using CrestApps.OrchardCore.Calendars.Core.Indexes;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Calendars.Core.Services;

/// <summary>
/// Gives every calendar whose feed secret was stored before secrets were hashed its hash and its protected copy, and
/// saves it so the index holds the hash. The plain secret is kept for one release, so the previous release still opens
/// the feed if it is rolled back. Until its turn comes, a calendar's feed address opens as before.
/// </summary>
public sealed class CalendarFeedTokenBackfill : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Calendars.FeedTokens";

    private readonly ISession _session;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarFeedTokenBackfill"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="logger">The logger a calendar that can't be upgraded is logged to.</param>
    public CalendarFeedTokenBackfill(ISession session, IDataProtectionProvider dataProtectionProvider, ILogger<CalendarFeedTokenBackfill> logger)
    {
        _session = session;
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how many calendars one run visits.
    /// </summary>
    internal int BatchSize { get; init; } = CatalogIndexBackfill.DefaultBatchSize;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<Calendar, CalendarIndex>(
            _session,
            CalendarsConstants.CollectionName,
            context,
            calendar => CalendarFeedTokens.Backfill(calendar, _dataProtectionProvider),
            _logger,
            index => index.FeedToken != null,
            BatchSize,
            cancellationToken: cancellationToken);
}
