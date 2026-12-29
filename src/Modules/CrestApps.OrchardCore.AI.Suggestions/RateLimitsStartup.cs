using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Holds each user to a number of AI suggestion requests with Orchard Core's Rate Limits, which AI Suggestions depends on
/// (security gap G13): every request calls a model, so the limit caps the cost one user can run up as much as it protects the site.
/// </summary>
public sealed class RateLimitsStartup : StartupBase
{
    /// <summary>
    /// The rate-limit group of the request for a suggestion, held per signed-in user.
    /// </summary>
    public const string SuggestGroup = "ai-suggestions-suggest";

    /// <summary>
    /// The suggestions one user may ask for in ten minutes.
    /// </summary>
    public const int SuggestionsPerTenMinutes = AISuggestionToolBudget.PerTenMinutes;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            SuggestGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPolicy(SuggestGroup, SuggestionsPerTenMinutes, TimeSpan.FromMinutes(10), RateLimitPartitionHelpers.GetClientPartitionKey)));
}
