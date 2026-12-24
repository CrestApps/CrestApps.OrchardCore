using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Reviews.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reviews;

/// <summary>
/// Registers the product review AI tools when the Orchard Core AI Agent feature is on, with the permission of Commerce › Reviews.
/// </summary>
[Feature(ReviewsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListProductReviewsTool>(ListProductReviewsTool.TheName)
            .WithTitle(S["List product reviews"])
            .WithDescription(S["Lists product reviews by status (default: waiting for approval) and optionally by product, with paging: rating, title, text, author, verified purchase, photos. With a product ID it also returns the product's average rating and count."])
            .WithCategory(S["Product reviews"])
            .AsRead()
            .RequirePermission(ReviewsPermissions.ManageReviews)
            .Selectable();

        services.AddCoreAITool<ModerateProductReviewTool>(ModerateProductReviewTool.TheName)
            .WithTitle(S["Moderate product review"])
            .WithDescription(S["Approves a review so it shows on the product page and counts toward its rating, or rejects it so it is hidden (action: approve or reject). A rejected review can be approved later."])
            .WithCategory(S["Product reviews"])
            .AsWrite()
            .RequirePermission(ReviewsPermissions.ManageReviews)
            .Selectable();

        services.AddCoreAITool<DeleteProductReviewTool>(DeleteProductReviewTool.TheName)
            .WithTitle(S["Delete product review"])
            .WithDescription(S["Permanently deletes one product review. Prefer rejecting; use delete for spam or personal data that must be removed."])
            .WithCategory(S["Product reviews"])
            .AsDestructive()
            .RequirePermission(ReviewsPermissions.ManageReviews)
            .Selectable();
    }
}
