using System.Security.Claims;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps who stated that a lawyer reviewed which rules. Only a person who manages the rules can state it, each statement
/// is for the rules as they read at that moment, and no import brings one.
/// </summary>
public sealed class OutboundRuleReviews
{
    /// <summary>
    /// The longest a review counts, in months.
    /// </summary>
    public const int MaximumMonths = 24;

    private readonly OutboundRuleCatalog _catalog;
    private readonly OutboundRuleConfirmationStore _confirmations;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleReviews"/> class.
    /// </summary>
    /// <param name="catalog">The rules.</param>
    /// <param name="confirmations">The reviews stated on this site.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="clock">The clock.</param>
    public OutboundRuleReviews(
        OutboundRuleCatalog catalog,
        OutboundRuleConfirmationStore confirmations,
        IAuthorizationService authorizationService,
        IClock clock)
    {
        _catalog = catalog;
        _confirmations = confirmations;
        _authorizationService = authorizationService;
        _clock = clock;
    }

    /// <summary>
    /// Returns the first and the last day a review can count until.
    /// </summary>
    public (DateOnly First, DateOnly Last) GetDueRange()
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow);

        return (today.AddDays(1), today.AddMonths(MaximumMonths));
    }

    /// <summary>
    /// Writes a statement down for every rule of its places.
    /// </summary>
    /// <param name="user">The person who states it.</param>
    /// <param name="statement">The statement.</param>
    /// <returns>How many rules it covers; 0 when the person may not state it or it isn't complete.</returns>
    public async Task<int> ConfirmAsync(ClaimsPrincipal user, OutboundReviewStatement statement)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(statement);

        var (first, last) = GetDueRange();
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(statement.Reviewer) ||
            string.IsNullOrWhiteSpace(statement.Reference) ||
            string.IsNullOrEmpty(userId) ||
            statement.ReviewDue < first ||
            statement.ReviewDue > last ||
            !await _authorizationService.AuthorizeAsync(user, OutboundRulesPermissions.ManageOutboundRules))
        {
            return 0;
        }

        var places = statement.Places.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nowUtc = _clock.UtcNow;
        var confirmed = (await _catalog.GetRulesAsync())
            .Where(entry => places.Contains(entry.Place.Code))
            .Select(entry => new OutboundRuleConfirmation
            {
                RuleId = entry.Id,
                RuleHash = entry.Hash,
                Reviewer = statement.Reviewer.Trim(),
                Reference = statement.Reference.Trim(),
                ReviewDue = statement.ReviewDue,
                UserId = userId,
                UserName = user.Identity?.Name,
                ConfirmedUtc = nowUtc,
            })
            .ToArray();

        if (confirmed.Length > 0)
        {
            await _confirmations.SaveAsync(confirmed);
        }

        return confirmed.Length;
    }
}
