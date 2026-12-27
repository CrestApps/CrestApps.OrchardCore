using System.Net;
using System.Reflection;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.RateLimits;
using FeatureAttribute = OrchardCore.Modules.Manifest.FeatureAttribute;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// Asking for an AI suggestion is held per signed-in user (security gap G13): every request calls a model, and people
/// in one office share an address but not a budget.
/// </summary>
public sealed class AISuggestionRateLimitTests
{
    [Fact]
    public void TheSuggestAction_IsInTheSuggestionsRateLimitGroup()
    {
        var suggest = typeof(AISuggestionsController).GetMethod(nameof(AISuggestionsController.Suggest));

        var group = suggest?.GetCustomAttribute<RateLimitGroupAttribute>();

        Assert.NotNull(group);
        Assert.Equal([RateLimitsStartup.SuggestGroup], group.GroupNames);
    }

    [Fact]
    public void AISuggestions_CannotRunWithoutRateLimits()
    {
        // Arrange and act
        var feature = Assert.Single(typeof(AISuggestionsController).Assembly.GetCustomAttributes<FeatureAttribute>(), feature => feature.GetType() == typeof(FeatureAttribute) && feature.Id == AISuggestionsConstants.Feature.Area);

        // Assert: the budget is always on, not only on a site that happens to have Rate Limits enabled.
        Assert.Contains(OrchardCoreFeatureIds.RateLimits, feature.Dependencies);
        Assert.Empty(typeof(RateLimitsStartup).GetCustomAttributes<RequireFeaturesAttribute>());
    }

    [Fact]
    public void EachUser_HasABudgetOfTheirOwn_EvenFromOneAddress()
    {
        var services = new ServiceCollection();
        new RateLimitsStartup().ConfigureServices(services);
        var options = services.BuildServiceProvider().GetRequiredService<IOptions<RateLimitsOptions>>().Value;
        var limit = Assert.Single(options.GroupRateLimits, limit => limit.GroupName == RateLimitsStartup.SuggestGroup);

        using var pat = limit.Partitioner(Request("user-1")).Factory(limit.Partitioner(Request("user-1")).PartitionKey);
        var allowed = Enumerable.Range(0, RateLimitsStartup.SuggestionsPerTenMinutes).Count(_ =>
        {
            using var lease = pat.AttemptAcquire();

            return lease.IsAcquired;
        });
        using var refused = pat.AttemptAcquire();

        Assert.Equal(RateLimitsStartup.SuggestionsPerTenMinutes, allowed);
        Assert.False(refused.IsAcquired);
        Assert.Equal(limit.Partitioner(Request("user-1")).PartitionKey, limit.Partitioner(Request("user-1")).PartitionKey);
        Assert.NotEqual(limit.Partitioner(Request("user-1")).PartitionKey, limit.Partitioner(Request("user-2")).PartitionKey);
    }

    private static DefaultHttpContext Request(string userId)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")),
        };
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");

        return context;
    }
}
