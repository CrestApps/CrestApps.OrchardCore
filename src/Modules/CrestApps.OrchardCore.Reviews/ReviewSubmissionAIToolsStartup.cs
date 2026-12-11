using CrestApps.Core.AI;
using CrestApps.OrchardCore.Reviews.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reviews;

/// <summary>
/// Registers the signed-in buyer's own review tool whenever the Reviews and AI features are on. It needs
/// <c>SubmitReviews</c>, as the review form of the product page does, and asks for approval, because the review is
/// posted under the buyer's name.
/// </summary>
[Feature(ReviewsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ReviewSubmissionAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReviewSubmissionAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ReviewSubmissionAIToolsStartup(IStringLocalizer<ReviewSubmissionAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SubmitProductReviewTool>(SubmitProductReviewTool.TheName)
            .WithTitle(S["Submit Product Review"])
            .WithDescription(S["Posts the signed-in buyer's review of a product they may review: 1 to 5 stars, a title and the text. It replaces their earlier review of the product, and may wait for the store's approval before it shows."])
            .WithCategory(S["Product Reviews"])
            .AsExternal()
            .Selectable();
    }
}
