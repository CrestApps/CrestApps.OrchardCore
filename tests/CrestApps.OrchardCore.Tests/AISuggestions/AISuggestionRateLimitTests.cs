using System.Net;
using System.Reflection;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Controllers;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.RateLimits;
using OrchardCore.Security.Permissions;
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
    public async Task TheAITool_HoldsEachUserToTheSameNumber()
    {
        // Arrange: a tool call is not a request to the Suggest action, so its rate-limit group never sees it.
        var services = new ServiceCollection();
        services.AddAISuggestionsCore();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        await using var provider = services.BuildServiceProvider();
        var accessor = provider.GetRequiredService<IHttpContextAccessor>();
        var kind = new CountingKind();
        var tool = new AISuggestionTool<CountingKind>(kind);

        async Task<string> AskAsync(string userId)
        {
            accessor.HttpContext = Request(userId);

            return (await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object> { ["id"] = "r1" }) { Services = provider }, TestContext.Current.CancellationToken))?.ToString();
        }

        // Act
        for (var index = 0; index < RateLimitsStartup.SuggestionsPerTenMinutes; index++)
        {
            await AskAsync("user-1");
        }

        var refused = await AskAsync("user-1");
        var another = await AskAsync("user-2");

        // Assert: the refused call never reached the model.
        Assert.StartsWith("Too many suggestions", refused, StringComparison.Ordinal);
        Assert.Equal("No model.", another);
        Assert.Equal(RateLimitsStartup.SuggestionsPerTenMinutes + 1, kind.Calls);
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

    public sealed class CountingKind : AISuggestionKindBase
    {
        public int Calls { get; private set; }

        public override string Name => "Counting";

        public override LocalizationSource DisplayName => null;

        public override string SubjectKind => "ExpenseReport";

        public override string ToolDescription => "Counts what it is asked.";

        public override Permission ToolPermission => null;

        public override Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public override Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
        {
            Calls++;

            return Task.FromResult(AISuggestionResult.Fail("No model."));
        }

        public override Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
            => null;
    }
}
