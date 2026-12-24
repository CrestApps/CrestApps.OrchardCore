using CrestApps.OrchardCore.Reviews.AI;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Reviews.AI;

/// <summary>
/// The review tools run for whoever may chat with the AI, without checking permissions, and check their arguments
/// before they read a review. <c>ReviewService</c> reads reviews through YesSql index queries, so its list, moderate and
/// delete paths are not run here.
/// </summary>
public sealed class ReviewsAIToolTests
{
    [Fact]
    public async Task ModerateProductReview_RunsForACallerWhoIsNotSignedIn()
    {
        // Act
        var result = await InvokeAsync(ModerateProductReviewTool.TheName, Build(signedIn: false), new() { ["reviewId"] = "review-1", ["action"] = "hide" });

        // Assert
        Assert.Equal("Nothing was changed: action must be approve or reject.", result);
    }

    [Fact]
    public async Task ListProductReviews_RunsForACallerHoldingNoPermission_AndChecksNone()
    {
        // Arrange
        var services = Build(authorize: (_, _) => false);

        // Act
        var result = await InvokeAsync(ListProductReviewsTool.TheName, services, new() { ["status"] = "flagged" });

        // Assert
        Assert.StartsWith("Nothing was listed: status must be", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task ListProductReviews_RefusesAnUnknownStatus()
    {
        // Act
        var result = await InvokeAsync(ListProductReviewsTool.TheName, Build(), new() { ["status"] = "flagged" });

        // Assert
        Assert.StartsWith("Nothing was listed: status must be", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ModerateProductReview_RefusesAnUnknownAction()
    {
        // Act
        var result = await InvokeAsync(ModerateProductReviewTool.TheName, Build(), new() { ["reviewId"] = "review-1", ["action"] = "hide" });

        // Assert
        Assert.Equal("Nothing was changed: action must be approve or reject.", result);
    }

    [Fact]
    public async Task Tool_RefusesAnArgumentItDoesNotDeclare()
    {
        // Act
        var result = await InvokeAsync(DeleteProductReviewTool.TheName, Build(), new() { ["reviewId"] = "review-1", ["force"] = true });

        // Assert
        Assert.Contains("'force' is not an argument of deleteProductReview", result, StringComparison.Ordinal);
    }

    private static ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
        => AgentToolTestContext.CreateServices(signedIn, authorize).BuildServiceProvider();

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            ListProductReviewsTool.TheName => new ListProductReviewsTool(),
            ModerateProductReviewTool.TheName => new ModerateProductReviewTool(),
            _ => new DeleteProductReviewTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
