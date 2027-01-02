using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.KnowledgeBase.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Reminds an article's owner to review it on its review date, as a kind of follow-up.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class LifecycleFollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SiteCalendar>();
        services.TryAddScoped<KnowledgeArticleReviewScheduler>();
        services.AddLazy<KnowledgeArticleReviewScheduler>();
        services.AddFollowUpKind<KnowledgeArticleReviewFollowUpHandler>(KnowledgeLifecycleConstants.ReviewFollowUpKind, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<LifecycleFollowUpsStartup>("Knowledge article review");
            kind.Description = LocalizationSource.Create<LifecycleFollowUpsStartup>("Reminds the owner of a published article to review it. The days are counted from the article's review date: 0 is the day itself.");
            kind.DefaultOffsets = [TimeSpan.Zero];
        });
        services.AddScoped<IContentHandler, KnowledgeArticleReviewFollowUpTrigger>();
        services.AddResumableStep<KnowledgeArticleReviewFollowUpsStep>();
        services.AddDataMigration<KnowledgeArticleReviewFollowUpsMigrations>();
    }
}
