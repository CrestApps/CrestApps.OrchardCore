using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using YesSql;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Tells an article's owner it is due for review: the Notifications feature's notifications, when it is on.
/// </summary>
public interface IKnowledgeArticleReviewNotifier
{
    /// <summary>
    /// Tells the owner an article is due for review.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="ownerId">The owner's user id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task NotifyAsync(ContentItem article, string ownerId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reminds owners of the published articles whose review date has come, once per review date: the article keeps the
/// review date its owner was reminded of, and a new review date starts the next reminder.
/// </summary>
public sealed class KnowledgeArticleReviewReminders
{
    private const int BatchSize = 100;

    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleReviewReminders"/> class.
    /// </summary>
    public KnowledgeArticleReviewReminders(ISession session, IContentManager contentManager, ILocalClock localClock, IClock clock, IServiceProvider services, ILogger<KnowledgeArticleReviewReminders> logger)
    {
        _session = session;
        _contentManager = contentManager;
        _localClock = localClock;
        _clock = clock;
        _services = services;
        _logger = logger;
    }

    /// <summary>
    /// Reminds the owners of the articles due for review today (in the site's time zone) or before.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many owners were reminded.</returns>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken = default)
    {
        var today = (await _localClock.ConvertToLocalAsync(new DateTimeOffset(_clock.UtcNow, TimeSpan.Zero))).Date;
        var due = await _session.QueryIndex<KnowledgeArticleLifecycleIndex>(index => index.ReviewReminderDue && index.ReviewDate <= today)
            .OrderBy(index => index.ReviewDate)
            .Take(BatchSize)
            .ListAsync(cancellationToken);
        var sent = 0;

        foreach (var row in due)
        {
            if (await _contentManager.GetAsync(row.ContentItemId, VersionOptions.Latest) is not { } article
                || !article.TryGet<KnowledgeArticleLifecyclePart>(out var part)
                || part.ReviewDate is not { } reviewDate
                || part.ReviewReminderSentFor == reviewDate)
            {
                continue;
            }

            // Recorded first: a failed notification is logged, never sent twice.
            part.ReviewReminderSentFor = reviewDate;
            article.Apply(part);
            await _contentManager.UpdateAsync(article);

            try
            {
                if (_services.GetService<IKnowledgeArticleReviewNotifier>() is { } notifier)
                {
                    await notifier.NotifyAsync(article, part.OwnerId, cancellationToken);
                }

                foreach (var observer in _services.GetServices<IKnowledgeArticleLifecycleObserver>())
                {
                    await observer.ReviewDueAsync(article, cancellationToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An article's review reminder failed.");
            }

            sent++;
        }

        return sent;
    }
}

/// <summary>
/// Reminds owners of the articles due for review, through Orchard's notifications.
/// </summary>
internal sealed class KnowledgeArticleReviewNotifier : IKnowledgeArticleReviewNotifier
{
    private readonly INotificationService _notifications;
    private readonly Microsoft.AspNetCore.Identity.UserManager<global::OrchardCore.Users.IUser> _userManager;

    internal readonly IStringLocalizer S;

    public KnowledgeArticleReviewNotifier(INotificationService notifications, Microsoft.AspNetCore.Identity.UserManager<global::OrchardCore.Users.IUser> userManager, IStringLocalizer<KnowledgeArticleReviewNotifier> stringLocalizer)
    {
        _notifications = notifications;
        _userManager = userManager;
        S = stringLocalizer;
    }

    public async Task NotifyAsync(ContentItem article, string ownerId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(ownerId) || await _userManager.FindByIdAsync(ownerId) is not { } owner)
        {
            return;
        }

        await _notifications.SendAsync(owner, new NotificationMessage
        {
            Subject = S["Review the article {0}", article.DisplayText],
            Summary = S["The article {0} is due for review. Check that it is still right, then set its next review date.", article.DisplayText],
            TextBody = S["The article {0} is due for review. Check that it is still right, then set its next review date.", article.DisplayText],
        }, cancellationToken);
    }
}

/// <summary>
/// Reminds owners of the articles due for review.
/// </summary>
[BackgroundTask(
    Title = "Remind knowledge article reviews",
    Schedule = "0 * * * *",
    Description = "Reminds the owners of the published knowledge articles whose review date has come, once per review date.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
public sealed class KnowledgeArticleReviewBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run => run.AddItems(await serviceProvider.GetRequiredService<KnowledgeArticleReviewReminders>().SendDueAsync(cancellationToken), "reminded"));
}
