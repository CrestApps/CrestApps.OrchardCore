using System.Globalization;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data.Migration;
using YesSql;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Keeps the follow-up of an article's review with its review date: schedules one for the owner of a published article
/// when the date or the owner is set or changed, and cancels it when the date is cleared or the article leaves the help
/// center.
/// </summary>
internal sealed class KnowledgeArticleReviewScheduler
{
    /// <summary>
    /// The data key of the review date a follow-up is about, as yyyy-MM-dd.
    /// </summary>
    public const string ReviewDateKey = "ReviewDate";

    private readonly IFollowUpService _followUps;
    private readonly SiteCalendar _siteCalendar;

    // Canceling is applied once the save commits, so until then the follow-up still reads as open.
    private readonly HashSet<string> _canceled = new(StringComparer.Ordinal);

    internal readonly IStringLocalizer S;

    public KnowledgeArticleReviewScheduler(IFollowUpService followUps, SiteCalendar siteCalendar, IStringLocalizer<KnowledgeArticleReviewScheduler> stringLocalizer)
    {
        _followUps = followUps;
        _siteCalendar = siteCalendar;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets whether a follow-up is about a review date.
    /// </summary>
    public static bool IsAbout(FollowUp followUp, DateOnly reviewDate)
        => followUp.Data is { } data && data.TryGetValue(ReviewDateKey, out var kept) && string.Equals(kept, Format(reviewDate), StringComparison.Ordinal);

    /// <summary>
    /// Gets whether a follow-up reminds a user.
    /// </summary>
    public static bool IsFor(FollowUp followUp, string ownerId)
        => string.Equals(followUp.Recipient.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase)
            && string.Equals(followUp.Recipient.Id, ownerId, StringComparison.Ordinal);

    /// <summary>
    /// Schedules or cancels the review follow-up of an article. Calling it again changes nothing: an owner reminded of a
    /// review date is not reminded of it again, and a follow-up a person canceled stays canceled.
    /// </summary>
    /// <param name="article">The article's latest version, or its published one when the draft over it is discarded.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when a follow-up was scheduled.</returns>
    public async Task<bool> SyncAsync(ContentItem article, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(article);

        if (!article.TryGet<KnowledgeArticleLifecyclePart>(out var part))
        {
            return false;
        }

        var subject = new RecordRef(RecordKinds.ContentItem, article.ContentItemId);
        var latest = (await _followUps.ListBySubjectAsync(subject, cancellationToken))
            .Where(followUp => string.Equals(followUp.Kind, KnowledgeLifecycleConstants.ReviewFollowUpKind, StringComparison.OrdinalIgnoreCase))
            .MaxBy(followUp => followUp.Sequence);
        var isOpen = latest is { IsOpen: true } && !_canceled.Contains(article.ContentItemId);

        if (part.State == KnowledgeArticleState.Published && !string.IsNullOrEmpty(part.OwnerId) && part.ReviewDate is { } reviewDate)
        {
            if (latest is not null
                && IsAbout(latest, reviewDate)
                && ((isOpen && IsFor(latest, part.OwnerId))
                    || latest.State == FollowUpState.Completed
                    || (latest.State == FollowUpState.Canceled && !string.IsNullOrEmpty(latest.StateChangedBy))))
            {
                return false;
            }

            if (reviewDate >= await _siteCalendar.GetTodayAsync())
            {
                // Scheduling cancels the open one about the earlier date or for the earlier owner.
                _canceled.Remove(article.ContentItemId);

                return await _followUps.ScheduleAsync(new FollowUpRequest
                {
                    Kind = KnowledgeLifecycleConstants.ReviewFollowUpKind,
                    Subject = subject,
                    AnchorUtc = CalendarTime.ToUtc(reviewDate.ToDateTime(TimeOnly.MinValue), await _siteCalendar.GetTimeZoneIdAsync()),
                    Recipient = new PartyRef(PartyKinds.User, part.OwnerId),
                    Data = new Dictionary<string, string>
                    {
                        [ReviewDateKey] = Format(reviewDate),
                    },
                }, cancellationToken) is not null;
            }
        }

        if (isOpen)
        {
            _canceled.Add(article.ContentItemId);
            await _followUps.CancelAsync(KnowledgeLifecycleConstants.ReviewFollowUpKind, subject, S["The article is not published, or has no owner or no review date to come."], cancellationToken);
        }

        return false;
    }

    private static string Format(DateOnly date)
        => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// Keeps an article's review follow-up when the article is saved, whoever saves it: the editor, a recipe, an import, a
/// workflow or an AI tool. A removed article's follow-ups are canceled by the Follow-ups feature.
/// </summary>
internal sealed class KnowledgeArticleReviewFollowUpTrigger : ContentHandlerBase
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleReviewFollowUpTrigger"/> class.
    /// </summary>
    /// <param name="services">The services; the scheduler is resolved when used, as what it uses may need the content
    /// manager, which is built from the content handlers.</param>
    public KnowledgeArticleReviewFollowUpTrigger(IServiceProvider services)
    {
        _services = services;
    }

    public override Task CreatedAsync(CreateContentContext context)
        => SyncLatestAsync(context.ContentItem);

    public override Task UpdatedAsync(UpdateContentContext context)
        => SyncLatestAsync(context.ContentItem);

    public override Task DraftSavedAsync(SaveDraftContentContext context)
        => SyncLatestAsync(context.ContentItem);

    public override Task PublishedAsync(PublishContentContext context)
        => SyncLatestAsync(context.ContentItem);

    public override Task ImportedAsync(ImportContentContext context)
        => SyncLatestAsync(context.ContentItem);

    public override Task RestoredAsync(RestoreContentContext context)
        => SyncLatestAsync(context.ContentItem);

    public override async Task RemovedAsync(RemoveContentContext context)
    {
        // A discarded draft leaves the published version, with its own review date.
        if (!context.NoActiveVersionLeft
            && context.ContentItem.Has<KnowledgeArticleLifecyclePart>()
            && await _services.GetRequiredService<IContentManager>().GetAsync(context.ContentItem.ContentItemId, VersionOptions.Published) is { } published)
        {
            await SyncAsync(published);
        }
    }

    private Task SyncLatestAsync(ContentItem article)
        => article.Latest && article.Has<KnowledgeArticleLifecyclePart>() ? SyncAsync(article) : Task.CompletedTask;

    private Task<bool> SyncAsync(ContentItem article)
        => _services.GetRequiredService<KnowledgeArticleReviewScheduler>().SyncAsync(article);
}

/// <summary>
/// Reminds the owner of an article that it is due for review, then tells the lifecycle observers.
/// </summary>
internal sealed class KnowledgeArticleReviewFollowUpHandler : IFollowUpKindHandler
{
    private readonly IContentManager _contentManager;
    private readonly IFollowUpNoticeSender _sender;
    private readonly IEnumerable<IKnowledgeArticleLifecycleObserver> _observers;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public KnowledgeArticleReviewFollowUpHandler(
        IContentManager contentManager,
        IFollowUpNoticeSender sender,
        IEnumerable<IKnowledgeArticleLifecycleObserver> observers,
        ILogger<KnowledgeArticleReviewFollowUpHandler> logger,
        IStringLocalizer<KnowledgeArticleReviewFollowUpHandler> stringLocalizer)
    {
        _contentManager = contentManager;
        _sender = sender;
        _observers = observers;
        _logger = logger;
        S = stringLocalizer;
    }

    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var followUp = context.FollowUp;

        if (await _contentManager.GetAsync(followUp.Subject.Id, VersionOptions.Latest) is not { } article
            || !article.TryGet<KnowledgeArticleLifecyclePart>(out var part))
        {
            return FollowUpStepResult.Stop(S["The article was deleted."]);
        }

        if (part.State != KnowledgeArticleState.Published)
        {
            return FollowUpStepResult.Stop(S["The article is no longer published."]);
        }

        if (part.ReviewDate is not { } reviewDate || !KnowledgeArticleReviewScheduler.IsAbout(followUp, reviewDate))
        {
            return FollowUpStepResult.Stop(S["The article's review date changed."]);
        }

        if (!KnowledgeArticleReviewScheduler.IsFor(followUp, part.OwnerId))
        {
            return FollowUpStepResult.Stop(S["The article has another owner."]);
        }

        var text = S["The article {0} is due for review. Check that it is still right, then set its next review date.", article.DisplayText];
        var told = await _sender.SendAsync(new FollowUpNotice
        {
            FollowUp = followUp,
            Subject = S["Review the article {0}", article.DisplayText],
            Summary = text,
            Text = text,
        }, cancellationToken);

        foreach (var observer in _observers)
        {
            try
            {
                await observer.ReviewDueAsync(article, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The owner was told: failing the step would tell them again.
                _logger.LogError(exception, "A knowledge article lifecycle observer failed.");
            }
        }

        return told ? FollowUpStepResult.Sent() : FollowUpStepResult.Skipped(S["The article's owner could not be told."]);
    }
}

/// <summary>
/// Schedules the reviews of the articles published before the Follow-ups feature was turned on, a page of articles a
/// run. An article that already has its follow-up is left as it is, so running it again changes nothing.
/// </summary>
internal sealed class KnowledgeArticleReviewFollowUpsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "KnowledgeBase.ReviewFollowUps";

    /// <summary>
    /// The number of articles read in one run.
    /// </summary>
    public const int PageSize = 100;

    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly KnowledgeArticleReviewScheduler _scheduler;

    public KnowledgeArticleReviewFollowUpsStep(ISession session, IContentManager contentManager, KnowledgeArticleReviewScheduler scheduler)
    {
        _session = session;
        _contentManager = contentManager;
        _scheduler = scheduler;
    }

    public string Name => StepName;

    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var after = long.TryParse(context.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var last) ? last : 0;
        var rows = (await _session.QueryIndex<KnowledgeArticleLifecycleIndex>(index => index.Id > after && index.ReviewDate != null)
            .OrderBy(index => index.Id)
            .Take(PageSize)
            .ListAsync(cancellationToken)).ToList();

        foreach (var row in rows)
        {
            if (await _contentManager.GetAsync(row.ContentItemId, VersionOptions.Latest) is { } article)
            {
                await _scheduler.SyncAsync(article, cancellationToken);
            }

            context.Cursor = row.Id.ToString(CultureInfo.InvariantCulture);
        }

        return rows.Count < PageSize;
    }
}

/// <summary>
/// Asks for <see cref="KnowledgeArticleReviewFollowUpsStep"/> the first time Knowledge Base Lifecycle and Follow-ups are
/// on together.
/// </summary>
internal sealed class KnowledgeArticleReviewFollowUpsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public KnowledgeArticleReviewFollowUpsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(KnowledgeArticleReviewFollowUpsStep.StepName);

        return 1;
    }
}
