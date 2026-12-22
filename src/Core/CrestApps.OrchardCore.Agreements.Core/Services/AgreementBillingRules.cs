using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Which terms an agreement may have while no feature bills them (<see cref="AgreementBillingOptions"/>). What an
/// agreement had already stays, as when a billing feature is turned off.
/// </summary>
internal static class AgreementBillingRules
{
    /// <summary>
    /// Tells whether agreements may be given a kind.
    /// </summary>
    /// <param name="billing">What is billed.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>Whether they may.</returns>
    public static bool Offers(AgreementBillingOptions billing, string kind)
        => kind switch
        {
            AgreementKinds.Retainer => billing.MoneyEntitlements,
            AgreementKinds.FixedPrice => billing.Milestones,
            _ => true,
        };

    /// <summary>
    /// Finds the terms an agreement gains that nothing bills.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="stored">The agreement as it is stored; <see langword="null"/> for a new one.</param>
    /// <param name="billing">What is billed.</param>
    /// <param name="S">The texts.</param>
    /// <returns>The errors.</returns>
    public static IEnumerable<ValidationResult> Validate(Agreement agreement, Agreement stored, AgreementBillingOptions billing, IStringLocalizer S)
    {
        // A renewal repeats terms agreed before.
        if (stored is null && !string.IsNullOrEmpty(agreement.ParentAgreementId))
        {
            yield break;
        }

        if (!string.IsNullOrEmpty(agreement.Kind) && agreement.Kind != stored?.Kind && !Offers(billing, agreement.Kind))
        {
            yield return new ValidationResult(S["This kind of agreement needs a feature that bills it, and none is on."], [nameof(Agreement.Kind)]);
        }

        foreach (var error in Validate(agreement.Entitlements, stored?.Entitlements, agreement.Milestones, stored?.Milestones, billing, S, nameof(Agreement.Entitlements), nameof(Agreement.Milestones)))
        {
            yield return error;
        }
    }

    /// <summary>
    /// Finds the entitlements and milestones gained that nothing bills.
    /// </summary>
    public static IEnumerable<ValidationResult> Validate(List<AgreementEntitlement> entitlements, List<AgreementEntitlement> storedEntitlements, List<AgreementMilestone> milestones, List<AgreementMilestone> storedMilestones, AgreementBillingOptions billing, IStringLocalizer S, string entitlementsMember, string milestonesMember)
    {
        if (!billing.MoneyEntitlements && (entitlements ?? []).Exists(entitlement => entitlement.Kind == EntitlementKind.Money
            && (storedEntitlements ?? []).Find(candidate => candidate.Id == entitlement.Id)?.Kind != EntitlementKind.Money))
        {
            yield return new ValidationResult(S["An amount of money needs a feature that bills it, and none is on."], [entitlementsMember]);
        }

        if (!billing.PricedTopUps && (entitlements ?? []).Exists(entitlement => entitlement.TopUp is { Price: > 0 }
            && (storedEntitlements ?? []).Find(candidate => candidate.Id == entitlement.Id)?.TopUp is not { Price: > 0 }))
        {
            yield return new ValidationResult(S["An automatic top-up with a price needs a feature that bills it, and none is on. Leave the price empty to add the hours without a charge."], [entitlementsMember]);
        }

        if (!billing.Milestones && (milestones ?? []).Exists(milestone => (storedMilestones ?? []).TrueForAll(candidate => candidate.Id != milestone.Id)))
        {
            yield return new ValidationResult(S["Milestones need a feature that bills them, and none is on."], [milestonesMember]);
        }
    }
}
