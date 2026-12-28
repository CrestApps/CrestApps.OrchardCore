using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.KnowledgeBase.Migrations;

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
