using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Reviews.Models;
using CrestApps.OrchardCore.Reviews.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Reviews.AI;

/// <summary>
/// Posts the signed-in buyer's own review of a product, as the review form of the product page does: it needs
/// <see cref="ReviewsPermissions.SubmitReviews"/>, a published product (<see cref="ReviewService.FindReviewableProductAsync"/>) and a
/// rating of 1 to 5 stars (<see cref="ReviewService.IsValidRating"/>), and
/// <see cref="ReviewService.SubmitAsync"/> decides whether the buyer may review it (when the store asks for it, only a
/// buyer with a paid order of it), replaces the buyer's earlier review of it, and holds it for approval when the store
/// asks for that. Photos are added on the product page only; an earlier review's photos are kept. It always asks for
/// approval, because the review is posted under the buyer's name.
/// </summary>
internal sealed class SubmitProductReviewTool : ReviewsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "submitProductReview";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "productId": {
          "type": "string",
          "description": "The product's content item id, such as from getMyOrder's lines."
        },
        "rating": {
          "type": "integer",
          "description": "How many stars, 1 to 5."
        },
        "title": {
          "type": "string",
          "description": "A short title for the review."
        },
        "text": {
          "type": "string",
          "description": "The review in the buyer's own words."
        },
        "authorName": {
          "type": "string",
          "description": "The name shown with the review; the buyer's user name when left out."
        }
      },
      "required": ["productId", "rating"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Posts your review of a product you may review (when the store asks for it, one you bought): 1 to 5 stars, a title and the text. It replaces your earlier review of the product, and may wait for the store's approval before it shows.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ReviewsPermissions.SubmitReviews;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "productId") is not { } productId)
        {
            return "Nothing was posted: give the product's id.";
        }

        if (!TryReadInt(arguments, "rating", out var rating) || rating is null || !ReviewService.IsValidRating(rating.Value))
        {
            return $"Nothing was posted: give how many stars, 1 to {ReviewsConstants.MaxRating}.";
        }

        var product = await ReviewService.FindReviewableProductAsync(services.GetRequiredService<IContentManager>(), productId);

        if (product is null)
        {
            return $"Nothing was posted: no product for sale has the id '{productId}'.";
        }

        var userId = GetUserId(caller);
        var review = await services.GetRequiredService<ReviewService>().SubmitAsync(new ReviewSubmission
        {
            ProductId = productId,
            ProductTitle = product.DisplayText,
            UserId = userId,
            AuthorName = ReadString(arguments, "authorName") ?? caller.Identity?.Name,
            Rating = rating.Value,
            Title = ReadString(arguments, "title"),
            Body = ReadString(arguments, "text"),
        }, cancellationToken);

        if (review is null)
        {
            return $"Nothing was posted: only customers who bought {product.DisplayText} can review it.";
        }

        if (await CommitAsync(services, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        return Json(new
        {
            reviewId = review.ItemId,
            product = review.ProductTitle,
            rating = review.Rating,
            status = ToCamel(review.Status.ToString()),
            verifiedPurchase = review.VerifiedPurchase,
            message = review.Status == ReviewStatus.Pending
                ? "Thank you. The review will show once the store has approved it."
                : "Thank you for the review. It shows on the product page.",
        });
    }
}
