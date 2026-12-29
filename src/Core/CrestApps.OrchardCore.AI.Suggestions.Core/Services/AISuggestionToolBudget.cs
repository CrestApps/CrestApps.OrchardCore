using System.Security.Claims;
using System.Threading.RateLimiting;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// The suggestions each user of this tenant may ask for through the AI tools. A tool call is not a request to the
/// Suggest action, so that action's rate-limit group never sees it: this holds the tools to the same number (security
/// gap G13).
/// </summary>
internal sealed class AISuggestionToolBudget : IDisposable
{
    internal const int PerTenMinutes = 30;

    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(user =>
        RateLimitPartition.GetFixedWindowLimiter(user, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = PerTenMinutes,
            QueueLimit = 0,
            Window = TimeSpan.FromMinutes(10),
        }));

    /// <summary>
    /// Takes one suggestion from the user's budget.
    /// </summary>
    /// <param name="user">The signed-in caller.</param>
    /// <returns><see langword="false"/> when the user's budget is used up.</returns>
    public bool TryTake(ClaimsPrincipal user)
    {
        using var lease = _limiter.AttemptAcquire(user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.Identity?.Name ?? string.Empty);

        return lease.IsAcquired;
    }

    /// <inheritdoc/>
    public void Dispose()
        => _limiter.Dispose();
}
