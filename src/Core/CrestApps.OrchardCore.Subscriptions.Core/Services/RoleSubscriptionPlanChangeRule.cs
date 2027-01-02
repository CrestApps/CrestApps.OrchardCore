using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Says which roles a change of plan gives and takes.
/// </summary>
public sealed class RoleSubscriptionPlanChangeRule : ISubscriptionPlanChangeRule
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoleSubscriptionPlanChangeRule"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RoleSubscriptionPlanChangeRule(IStringLocalizer<RoleSubscriptionPlanChangeRule> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<SubscriptionPlanChangeNote>> DescribeAsync(Subscription subscription, ContentItem current, ContentItem target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(target);

        var before = subscription.Entitlements
            .Where(entitlement => string.Equals(entitlement.Kind, SubscriptionConstants.EntitlementKinds.Role, StringComparison.OrdinalIgnoreCase))
            .Select(entitlement => entitlement.Value)
            .ToArray();
        var after = target.TryGet<SubscriptionEntitlementPart>(out var part) ? part.RoleNames ?? [] : [];

        IReadOnlyList<SubscriptionPlanChangeNote> notes =
        [
            .. after.Except(before, StringComparer.OrdinalIgnoreCase)
                .Select(role => new SubscriptionPlanChangeNote(SubscriptionPlanChangeNoteKind.Gain, S["You become a member of '{0}'.", role])),
            .. before.Except(after, StringComparer.OrdinalIgnoreCase)
                .Select(role => new SubscriptionPlanChangeNote(SubscriptionPlanChangeNoteKind.Loss, S["You are no longer a member of '{0}'.", role])),
        ];

        return Task.FromResult(notes);
    }
}
