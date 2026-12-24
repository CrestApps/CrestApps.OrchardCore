using CrestApps.OrchardCore.Seo.Indexes;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentLocalization.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// Audits the pages of content items: fetches each page as a crawler does, runs the checks, scores the lenses and
/// keeps the latest audit of each item.
/// </summary>
internal sealed class SeoAuditService
{
    /// <summary>
    /// The most score points kept in an audit's history.
    /// </summary>
    internal const int HistoryLength = 90;

    /// <summary>
    /// The most published items of one content type that <see cref="QueueAsync"/> reads to queue the pages never audited.
    /// </summary>
    internal const int MaxQueuedNewPages = 10_000;

    private readonly IEnumerable<ISeoCheck> _checks;
    private readonly SeoPageReader _reader;
    private readonly ContentItemUrlResolver _urlResolver;
    private readonly ISeoContentVisibility _visibility;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISiteService _siteService;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAuditService"/> class.
    /// </summary>
    /// <param name="checks">The checks.</param>
    /// <param name="reader">The page reader.</param>
    /// <param name="urlResolver">The resolver of content item URLs.</param>
    /// <param name="visibility">The rule of which items are public pages.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SeoAuditService(
        IEnumerable<ISeoCheck> checks,
        SeoPageReader reader,
        ContentItemUrlResolver urlResolver,
        ISeoContentVisibility visibility,
        IContentDefinitionManager contentDefinitionManager,
        ISiteService siteService,
        ISession session,
        IClock clock,
        ILogger<SeoAuditService> logger)
    {
        _checks = checks;
        _reader = reader;
        _urlResolver = urlResolver;
        _visibility = visibility;
        _contentDefinitionManager = contentDefinitionManager;
        _siteService = siteService;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Gets the checks that run, without those the settings turn off.
    /// </summary>
    /// <param name="settings">The audit settings.</param>
    /// <returns>The checks, by id.</returns>
    public IReadOnlyList<ISeoCheck> GetChecks(SeoAuditSettings settings)
    {
        var disabled = new HashSet<string>(settings?.DisabledChecks ?? [], StringComparer.Ordinal);

        return _checks
            .GroupBy(check => check.Id, StringComparer.Ordinal)
            .Select(group => group.Last())
            .Where(check => !disabled.Contains(check.Id))
            .OrderBy(check => check.Category)
            .ThenByDescending(check => check.Severity)
            .ToList();
    }

    /// <summary>
    /// Gets every check that can run, including those turned off.
    /// </summary>
    /// <returns>The checks.</returns>
    public IReadOnlyList<ISeoCheck> GetAllChecks()
        => GetChecks(null);

    /// <summary>
    /// Gets the latest audit of a content item.
    /// </summary>
    /// <param name="contentItemId">The id of the content item.</param>
    /// <returns>The audit, or <see langword="null"/>.</returns>
    public Task<SeoPageAudit> GetAsync(string contentItemId)
        => _session.Query<SeoPageAudit, SeoPageAuditIndex>(index => index.ContentItemId == contentItemId).FirstOrDefaultAsync();

    /// <summary>
    /// Decides whether the audits cover a content type: one whose items have pages, among the chosen types if any.
    /// </summary>
    /// <param name="contentType">The content type.</param>
    /// <returns><see langword="true"/> when its items are audited.</returns>
    public async Task<bool> IsAuditedTypeAsync(string contentType)
        => (await GetAuditedTypesAsync()).Contains(contentType);

    /// <summary>
    /// Gets the content types whose items are audited.
    /// </summary>
    /// <returns>The names of the content types.</returns>
    public async Task<IReadOnlySet<string>> GetAuditedTypesAsync()
    {
        var settings = await _siteService.GetSettingsAsync<SeoAuditSettings>();
        var routable = (await _contentDefinitionManager.ListPageTypesAsync())
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (settings.ContentTypes is { Length: > 0 })
        {
            routable.IntersectWith(settings.ContentTypes);
        }

        return routable;
    }

    /// <summary>
    /// Marks a content item as waiting for an audit, which the background task runs soon.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <returns>A task.</returns>
    public async Task MarkAsync(ContentItem contentItem)
    {
        ArgumentNullException.ThrowIfNull(contentItem);

        var audit = await GetAsync(contentItem.ContentItemId) ?? new SeoPageAudit
        {
            ContentItemId = contentItem.ContentItemId,
        };

        audit.ContentType = contentItem.ContentType;
        audit.DisplayText = contentItem.DisplayText;
        audit.NeedsAudit = true;

        await _session.SaveAsync(audit);
    }

    /// <summary>
    /// Asks for pages to be audited again; the background task works through them over the next minutes. Pages never
    /// audited are audited too: the background task finds them for every type, and for one type they are queued here.
    /// </summary>
    /// <param name="contentType">The content type whose pages to audit, or <see langword="null"/> for every page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of pages queued.</returns>
    public async Task<int> QueueAsync(string contentType = null, CancellationToken cancellationToken = default)
    {
        var queued = 0;

        // The marked audits leave the query, so each batch is the first page of what is left.
        while (true)
        {
            var query = string.IsNullOrEmpty(contentType)
                ? _session.Query<SeoPageAudit, SeoPageAuditIndex>(index => !index.NeedsAudit)
                : _session.Query<SeoPageAudit, SeoPageAuditIndex>(index => !index.NeedsAudit && index.ContentType == contentType);
            var batch = (await query
                .OrderBy(index => index.Id)
                .Take(100)
                .ListAsync(cancellationToken))
                .ToList();

            if (batch.Count == 0)
            {
                break;
            }

            foreach (var audit in batch)
            {
                audit.NeedsAudit = true;
                await _session.SaveAsync(audit, cancellationToken: cancellationToken);
                queued++;
            }

            await _session.SaveChangesAsync(cancellationToken);
        }

        if (string.IsNullOrEmpty(contentType))
        {
            return queued;
        }

        // The background task finds pages never audited newest first, across every type; queue those of this type now so
        // the request covers all of them. An item excluded from audits loses its queued audit when the task reaches it.
        var audited = (await _session.QueryIndex<SeoPageAuditIndex>(index => index.ContentType == contentType).ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .ToHashSet(StringComparer.Ordinal);

        for (var skip = 0; skip < MaxQueuedNewPages; skip += 200)
        {
            var items = (await _session.QueryIndex<ContentItemIndex>(index => index.Published && index.ContentType == contentType)
                .OrderBy(index => index.Id)
                .Skip(skip)
                .Take(200)
                .ListAsync(cancellationToken))
                .ToList();

            if (items.Count == 0)
            {
                break;
            }

            foreach (var item in items.Where(item => audited.Add(item.ContentItemId)))
            {
                await _session.SaveAsync(new SeoPageAudit
                {
                    ContentItemId = item.ContentItemId,
                    ContentType = item.ContentType,
                    DisplayText = item.DisplayText,
                    NeedsAudit = true,
                }, cancellationToken: cancellationToken);
                queued++;
            }

            await _session.SaveChangesAsync(cancellationToken);
        }

        return queued;
    }

    /// <summary>
    /// Forgets the audit of a content item, such as when it is removed.
    /// </summary>
    /// <param name="contentItemId">The id of the content item.</param>
    /// <returns>A task.</returns>
    public async Task RemoveAsync(string contentItemId)
    {
        var audit = await GetAsync(contentItemId);

        if (audit is not null)
        {
            _session.Delete(audit);
        }
    }

    /// <summary>
    /// Audits the published page of a content item and saves the result.
    /// </summary>
    /// <param name="contentItem">The published content item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The audit.</returns>
    public async Task<SeoPageAudit> AuditAsync(ContentItem contentItem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentItem);

        var settings = await _siteService.GetSettingsAsync<SeoAuditSettings>();
        var audit = await GetAsync(contentItem.ContentItemId) ?? new SeoPageAudit { ContentItemId = contentItem.ContentItemId };

        audit.ContentType = contentItem.ContentType;
        audit.DisplayText = contentItem.DisplayText;
        audit.Culture = contentItem.TryGet<LocalizationPart>(out var localization) ? localization.Culture : null;
        audit.NeedsAudit = false;
        audit.AuditedUtc = _clock.UtcNow;
        audit.Error = null;

        var baseUrl = await _urlResolver.GetBaseUrlAsync();
        var path = await _urlResolver.GetPathAsync(contentItem);

        if (string.IsNullOrEmpty(baseUrl))
        {
            return await SaveFailureAsync(audit, "NoBaseUrl");
        }

        if (string.IsNullOrEmpty(path))
        {
            return await SaveFailureAsync(audit, "NoUrl");
        }

        if (!contentItem.Published)
        {
            return await SaveFailureAsync(audit, "NotPublished");
        }

        var url = ContentItemUrlResolver.ToAbsoluteUrl(baseUrl, path);
        var page = await _reader.ReadAsync(url, baseUrl, cancellationToken);
        var visibility = await _visibility.GetVisibilityAsync(contentItem);
        var context = await BuildContextAsync(contentItem, page, baseUrl, url, visibility, settings);
        var checks = GetChecks(settings);
        var results = new List<(ISeoCheck Check, SeoCheckResult Result)>();

        foreach (var check in checks)
        {
            SeoCheckResult result;

            try
            {
                result = await check.EvaluateAsync(context) ?? SeoCheckResult.NotApplicable;
            }
            catch (Exception ex) when (!ex.IsFatal() && ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "The SEO check '{CheckId}' failed on the content item '{ContentItemId}'.", check.Id, contentItem.ContentItemId);

                result = SeoCheckResult.NotApplicable;
            }

            // A page that did not load can only be judged on loading.
            if (page.StatusCode != 200 && check.Id != "technical.http-status")
            {
                result = SeoCheckResult.NotApplicable;
            }

            results.Add((check, result));
        }

        audit.Url = url;
        audit.StatusCode = page.StatusCode;
        audit.Title = page.Title;
        audit.MetaDescription = page.MetaDescription;
        audit.Words = context.Statistics?.Words ?? 0;
        audit.ReadingEase = context.Statistics?.ReadingEase;
        audit.ResponseMilliseconds = page.ResponseMilliseconds;
        audit.CheckSetVersion = GetCheckSetVersion(checks);
        audit.Checks = results.Select(item => new SeoPageAuditCheck
        {
            CheckId = item.Check.Id,
            Title = item.Check.Title,
            Category = item.Check.Category,
            Lenses = item.Check.Lenses,
            Severity = item.Check.Severity,
            Status = item.Result.Status,
            Score = item.Result.Status == SeoCheckStatus.NotApplicable ? 0 : Math.Clamp(item.Result.Score, 0, 1),
            Message = item.Result.Message,
            Recommendation = item.Result.Recommendation,
            Evidence = item.Result.Evidence?.ToList() ?? [],
            Source = item.Check.Source,
            SourceUrl = item.Check.SourceUrl,
        }).ToList();

        var scored = results.Select(item => (item.Check.Lenses, item.Check.Severity, item.Result)).ToList();

        audit.Scores = SeoScoring.Lenses.ToDictionary(lens => lens.ToString(), lens => SeoScoring.Score(lens, scored));

        AddHistory(audit);

        await _session.SaveAsync(audit, cancellationToken: cancellationToken);

        return audit;
    }

    /// <summary>
    /// Sums up the audits of the site: the average score of each lens, the pages in each grade and the issues found on
    /// the most pages.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The summary.</returns>
    public async Task<SeoSiteSummary> GetSiteSummaryAsync(CancellationToken cancellationToken = default)
    {
        var rows = (await _session.QueryIndex<SeoPageAuditIndex>().ListAsync(cancellationToken)).ToList();
        var audited = rows.Where(row => row.AuditedUtc is not null && row.SeoScore is not null).ToList();
        var issues = await _session.QueryIndex<SeoPageAuditIssueIndex>().ListAsync(cancellationToken);
        var checks = GetAllChecks().ToDictionary(check => check.Id, StringComparer.Ordinal);

        return new SeoSiteSummary
        {
            AuditedPages = audited.Count,
            WaitingPages = rows.Count(row => row.NeedsAudit),
            // Dates read from an index row come back with no kind; they are stored in UTC.
            LastAuditedUtc = audited.Max(row => row.AuditedUtc) is { } last ? DateTime.SpecifyKind(last, DateTimeKind.Utc) : null,
            Averages = SeoScoring.Lenses.ToDictionary(lens => lens, lens => Average(audited, lens)),
            Grades = Grades.Select(grade => (grade, audited.Count(row => SeoScoring.Grade(row.SeoScore) == grade))).ToList(),
            Issues = issues
                .GroupBy(issue => issue.CheckId, StringComparer.Ordinal)
                .Select(group =>
                {
                    var pages = group.Select(issue => issue.ContentItemId).Distinct(StringComparer.Ordinal).Count();

                    return checks.TryGetValue(group.Key, out var check)
                        ? new SeoIssueCount(group.Key, check.Title.Value, check.Severity, check.Lenses, pages)
                        : new SeoIssueCount(group.Key, group.Key, (SeoCheckSeverity)group.First().Severity, SeoLens.None, pages);
                })
                .OrderByDescending(issue => issue.Severity >= SeoCheckSeverity.Major)
                .ThenByDescending(issue => issue.Pages)
                .ToList(),
        };
    }

    /// <summary>
    /// Gets a lens's score from an index row.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="lens">The lens.</param>
    /// <returns>The score, or <see langword="null"/>.</returns>
    internal static int? GetScore(SeoPageAuditIndex row, SeoLens lens)
        => lens switch
        {
            SeoLens.Seo => row.SeoScore,
            SeoLens.Aeo => row.AeoScore,
            SeoLens.Geo => row.GeoScore,
            SeoLens.Aio => row.AioScore,
            _ => row.LlmoScore,
        };

    /// <summary>
    /// The grades, best first.
    /// </summary>
    internal static readonly string[] Grades = ["A", "B", "C", "D", "F"];

    private static int? Average(IReadOnlyCollection<SeoPageAuditIndex> rows, SeoLens lens)
    {
        var values = rows
            .Select(row => GetScore(row, lens))
            .Where(value => value is not null)
            .Select(value => value.Value)
            .ToList();

        return values.Count == 0 ? null : (int)Math.Round(values.Average(), MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Adds the audit's scores to its history: one point a day, the latest audit of the day winning.
    /// </summary>
    /// <param name="audit">The audit.</param>
    internal static void AddHistory(SeoPageAudit audit)
    {
        if (audit.AuditedUtc is not { } audited)
        {
            return;
        }

        audit.History.RemoveAll(point => point.AuditedUtc.Date == audited.Date);
        audit.History.Add(new SeoScorePoint
        {
            AuditedUtc = audited,
            Scores = new Dictionary<string, int?>(audit.Scores),
            CheckSetVersion = audit.CheckSetVersion,
        });

        if (audit.History.Count > HistoryLength)
        {
            audit.History.RemoveRange(0, audit.History.Count - HistoryLength);
        }
    }

    /// <summary>
    /// Gets an id of a set of checks, which changes when a check is added, removed or turned off.
    /// </summary>
    /// <param name="checks">The checks.</param>
    /// <returns>The id.</returns>
    internal static string GetCheckSetVersion(IEnumerable<ISeoCheck> checks)
        => SeoAuditHashes.Of(string.Join(',', checks.Select(check => check.Id).Order(StringComparer.Ordinal)))?[..8];

    private async Task<SeoAuditContext> BuildContextAsync(
        ContentItem contentItem,
        SeoPage page,
        string baseUrl,
        string url,
        SeoContentVisibilityResult visibility,
        SeoAuditSettings settings)
    {
        contentItem.TryGet<SearchOptimizationPart>(out var optimization);

        var context = new SeoAuditContext(contentItem, page, baseUrl)
        {
            ExpectedUrl = visibility.IsVisible && !string.IsNullOrEmpty(visibility.Url) ? visibility.Url : url,
            Culture = contentItem.TryGet<LocalizationPart>(out var localization) ? localization.Culture : null,
            FocusKeyphrase = string.IsNullOrWhiteSpace(optimization?.FocusKeyphrase) ? null : optimization.FocusKeyphrase.Trim(),
            TargetQuestions = optimization?.TargetQuestions?.Where(question => !string.IsNullOrWhiteSpace(question)).ToList() ?? [],
            Cornerstone = optimization?.Cornerstone ?? false,
            Thresholds = settings.ToThresholds(),
        };

        context.Statistics = TextStatistics.Measure(page.Text, context.Culture ?? page.Language);

        var llmsTxt = await _siteService.GetSettingsAsync<LlmsTxtSettings>();

        context.Properties[SeoAuditProperties.AICrawlerSettings] = await _siteService.GetSettingsAsync<AICrawlerSettings>();
        context.Properties[SeoAuditProperties.MarkdownPagesEnabled] = llmsTxt.MarkdownPagesEnabled && visibility.IsVisible;

        if (llmsTxt.Enabled)
        {
            context.Properties[SeoAuditProperties.ListedInLlmsTxt] = visibility.IsVisible &&
                ((llmsTxt.ContentTypes ?? []).Contains(contentItem.ContentType) || (llmsTxt.OptionalContentTypes ?? []).Contains(contentItem.ContentType));
        }

        var titleHash = SeoAuditHashes.Of(page.Title);

        if (titleHash is not null)
        {
            context.Properties[SeoAuditProperties.DuplicateTitles] = await _session.QueryIndex<SeoPageAuditIndex>(index =>
                index.TitleHash == titleHash && index.ContentItemId != contentItem.ContentItemId).CountAsync();
        }

        var descriptionHash = SeoAuditHashes.Of(page.MetaDescription);

        if (descriptionHash is not null)
        {
            context.Properties[SeoAuditProperties.DuplicateDescriptions] = await _session.QueryIndex<SeoPageAuditIndex>(index =>
                index.DescriptionHash == descriptionHash && index.ContentItemId != contentItem.ContentItemId).CountAsync();
        }

        return context;
    }

    private async Task<SeoPageAudit> SaveFailureAsync(SeoPageAudit audit, string error)
    {
        audit.Error = error;
        audit.Checks = [];
        audit.Scores = [];
        audit.StatusCode = 0;

        // What the last good audit read no longer describes the page: drop it, so its title and description stop
        // counting in the duplicate checks of other pages.
        audit.Url = null;
        audit.Title = null;
        audit.MetaDescription = null;
        audit.Words = 0;
        audit.ReadingEase = null;
        audit.ResponseMilliseconds = 0;

        await _session.SaveAsync(audit);

        return audit;
    }
}
