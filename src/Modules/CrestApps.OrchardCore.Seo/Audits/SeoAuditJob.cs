using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Seo.Indexes;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// Every five minutes: audits the pages marked after a publish, then, when scheduled audits are on, pages never
/// audited and pages whose audit is older than the re-audit interval, up to the settings' number of pages a run.
/// </summary>
internal sealed class SeoAuditJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SeoAudit";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// The most content items a run looks through for pages never audited.
    /// </summary>
    internal const int MaxScannedItems = 2000;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SeoAuditJob>("SEO page audits");
        job.Description = LocalizationSource.Create<SeoAuditJob>("Audits the pages of published content items for search engines and AI answers.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var settings = await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<SeoAuditSettings>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var contentManager = serviceProvider.GetRequiredService<IContentManager>();
        var audits = serviceProvider.GetRequiredService<SeoAuditService>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<SeoAuditJob>>();
        var limit = Math.Clamp(settings.PagesPerRun, 1, 200);

        // Audits of content types that are no longer audited, because the settings or the type changed, are dropped
        // so the lists and the averages show only the pages that are scored.
        var auditedTypes = (await audits.GetAuditedTypesAsync()).ToArray();
        var staleQuery = auditedTypes.Length == 0
            ? session.QueryIndex<SeoPageAuditIndex>()
            : session.QueryIndex<SeoPageAuditIndex>(index => index.ContentType.IsNotIn(auditedTypes));
        var stale = (await staleQuery
            .Take(limit)
            .ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .ToList();

        foreach (var id in stale)
        {
            await audits.RemoveAsync(id);
        }

        if (stale.Count > 0)
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        var ids = (await session.QueryIndex<SeoPageAuditIndex>(index => index.NeedsAudit)
            .OrderBy(index => index.Id)
            .Take(limit)
            .ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .ToList();

        if (ids.Count < limit)
        {
            ids.AddRange(await FindDueAsync(session, contentManager, audits, clock, settings, limit - ids.Count, ids, cancellationToken));
        }

        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var contentItem = await contentManager.GetAsync(id, VersionOptions.Published);

            try
            {
                if (contentItem is null || (contentItem.TryGet<SearchOptimizationPart>(out var optimization) && optimization.ExcludeFromAudits))
                {
                    await audits.RemoveAsync(id);
                }
                else
                {
                    await audits.AuditAsync(contentItem, cancellationToken);
                }

                await session.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (!ex.IsFatal() && ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The SEO audit of the content item '{ContentItemId}' failed.", id);
                run.ReportError(ex);
            }
        }
    }

    /// <summary>
    /// Finds published pages never audited, then pages whose audit is older than the interval.
    /// </summary>
    private static async Task<IList<string>> FindDueAsync(
        ISession session,
        IContentManager contentManager,
        SeoAuditService audits,
        IClock clock,
        SeoAuditSettings settings,
        int count,
        IList<string> taken,
        CancellationToken cancellationToken)
    {
        var types = (await audits.GetAuditedTypesAsync()).ToArray();

        if (types.Length == 0)
        {
            return [];
        }

        var due = new List<string>();
        var excluded = new HashSet<string>(taken, StringComparer.Ordinal);
        var audited = (await session.QueryIndex<SeoPageAuditIndex>().ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .ToHashSet(StringComparer.Ordinal);

        // Pages never audited, newest first, looking at the most recent items only so a run stays cheap; older
        // items are reached as the newer ones get their audit.
        for (var skip = 0; due.Count < count && skip < MaxScannedItems; skip += 200)
        {
            var batch = (await session.QueryIndex<ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types))
                .OrderByDescending(index => index.ModifiedUtc)
                .Skip(skip)
                .Take(200)
                .ListAsync(cancellationToken))
                .Select(index => index.ContentItemId)
                .ToList();

            if (batch.Count == 0)
            {
                break;
            }

            var candidates = batch.Where(id => !audited.Contains(id) && !excluded.Contains(id)).ToList();

            if (candidates.Count == 0)
            {
                continue;
            }

            // An item excluded from audits never gets an audit, so it would stay "never audited" and take a slot of
            // every run: leave it out here.
            var auditable = (await contentManager.GetAsync(candidates, VersionOptions.Published))
                .Where(item => !(item.TryGet<SearchOptimizationPart>(out var optimization) && optimization.ExcludeFromAudits))
                .Select(item => item.ContentItemId)
                .ToHashSet(StringComparer.Ordinal);

            due.AddRange(candidates.Where(auditable.Contains).Take(count - due.Count));
        }

        if (due.Count < count)
        {
            var before = clock.UtcNow.AddDays(-Math.Clamp(settings.ReauditDays, 1, 365));

            due.AddRange((await session.QueryIndex<SeoPageAuditIndex>(index => index.AuditedUtc < before)
                .OrderBy(index => index.AuditedUtc)
                .Take(count - due.Count + excluded.Count)
                .ListAsync(cancellationToken))
                .Select(index => index.ContentItemId)
                .Where(id => !excluded.Contains(id))
                .Take(count - due.Count));
        }

        return due;
    }
}
