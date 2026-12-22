using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The currency of an agreement's amounts of money. What bills an agreement has to know it, and no setting of the site
/// answers for it, so an agreement with money names its own. One saved without a currency before that was asked still
/// opens and saves; it is asked for once its money changes or it comes into force.
/// </summary>
internal static class AgreementCurrencyRules
{
    /// <summary>
    /// Tells whether an agreement has amounts of money and doesn't say in which currency.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="terms">What checks the terms of other modules, which may have amounts too.</param>
    /// <returns>Whether its currency is missing.</returns>
    public static bool IsMissing(Agreement agreement, IEnumerable<IAgreementTermsValidator> terms)
        => string.IsNullOrWhiteSpace(agreement.Currency) && AmountsOf(agreement, terms).Any();

    /// <summary>
    /// Tells whether someone may change the currency of an agreement or of an agreement type. It says what each price is
    /// worth, so someone who may not view the prices changes it only while there are none, or sets one that is missing.
    /// </summary>
    /// <param name="currency">The currency stored.</param>
    /// <param name="hasAmounts">Whether what is stored has amounts of money.</param>
    /// <param name="seesMoney">Whether the person may view agreement prices.</param>
    /// <returns>Whether they may change it.</returns>
    public static bool CanChange(string currency, bool hasAmounts, bool seesMoney)
        => seesMoney || !hasAmounts || string.IsNullOrWhiteSpace(currency);

    /// <summary>
    /// Tells whether an agreement has amounts of money.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="terms">What checks the terms of other modules, which may have amounts too.</param>
    /// <returns>Whether it has any.</returns>
    public static bool HasAmounts(Agreement agreement, IEnumerable<IAgreementTermsValidator> terms)
        => AmountsOf(agreement, terms).Any();

    /// <summary>
    /// Tells whether entitlements have amounts of money.
    /// </summary>
    /// <param name="entitlements">The entitlements.</param>
    /// <returns>Whether they have any.</returns>
    public static bool HasAmounts(IEnumerable<AgreementEntitlement> entitlements)
        => AmountsOf(entitlements).Any();

    /// <summary>
    /// Finds what is wrong with an agreement's currency.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="stored">The agreement as it is stored; <see langword="null"/> for a new one.</param>
    /// <param name="terms">What checks the terms of other modules, which may have amounts too.</param>
    /// <param name="S">The texts.</param>
    /// <returns>The errors.</returns>
    public static IEnumerable<ValidationResult> Validate(Agreement agreement, Agreement stored, IEnumerable<IAgreementTermsValidator> terms, IStringLocalizer S)
    {
        // A renewal repeats terms agreed before.
        if (stored is null && !string.IsNullOrEmpty(agreement.ParentAgreementId))
        {
            yield break;
        }

        var currency = agreement.Currency?.Trim();

        if (!string.IsNullOrEmpty(currency))
        {
            if (!string.Equals(currency, stored?.Currency, StringComparison.Ordinal) && !(currency.Length == 3 && currency.All(char.IsAsciiLetter)))
            {
                yield return new ValidationResult(S["The currency is a code of three letters, such as USD."], [nameof(Agreement.Currency)]);
            }
        }
        else if (AmountsOf(agreement, terms).Any() && (stored is null || !string.IsNullOrWhiteSpace(stored.Currency) || ComesIntoForce(agreement, stored) || GainsMoney(agreement, stored, terms)))
        {
            yield return new ValidationResult(S["Enter the currency of the agreement's recurring lines, prices and other amounts of money, such as USD."], [nameof(Agreement.Currency)]);
        }
    }

    /// <summary>
    /// Writes an amount with the code of its currency for people to read, such as <c>25.00 USD</c>: a symbol alone
    /// doesn't tell US dollars from Canadian ones.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The currency; without one the amount is written alone.</param>
    /// <param name="culture">The culture to write it in; the current one when <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string Format(decimal amount, string currency, IFormatProvider culture = null)
        => $"{CurrencyScale.FormatForDisplay(amount, currency, culture)} {currency}".TrimEnd();

    private static bool ComesIntoForce(Agreement agreement, Agreement stored)
        => stored.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature
            && agreement.Status is AgreementStatus.PendingSignature or AgreementStatus.Active
            && agreement.Status != stored.Status;

    // A price that was added or changed. One that was removed asks for nothing, nor does a line that is only described anew.
    private static bool GainsMoney(Agreement agreement, Agreement stored, IEnumerable<IAgreementTermsValidator> terms)
    {
        var before = AmountsOf(stored, terms).ToList();

        return AmountsOf(agreement, terms).Any(amount => !before.Remove(amount));
    }

    private static IEnumerable<(string Of, decimal Amount)> AmountsOf(Agreement agreement, IEnumerable<IAgreementTermsValidator> terms)
    {
        foreach (var line in agreement.Additions ?? [])
        {
            yield return (nameof(Agreement.Additions), line.UnitPrice);
        }

        foreach (var milestone in agreement.Milestones ?? [])
        {
            yield return (nameof(Agreement.Milestones), milestone.Amount);
        }

        foreach (var amount in AmountsOf(agreement.Entitlements))
        {
            yield return amount;
        }

        foreach (var validator in terms ?? [])
        {
            foreach (var amount in validator.GetAmounts(agreement) ?? [])
            {
                yield return (validator.GetType().Name, amount);
            }
        }
    }

    private static IEnumerable<(string Of, decimal Amount)> AmountsOf(IEnumerable<AgreementEntitlement> entitlements)
    {
        foreach (var entitlement in entitlements ?? [])
        {
            if (entitlement.Kind == EntitlementKind.Money)
            {
                yield return (nameof(EntitlementKind.Money), entitlement.Amount);
            }

            if (entitlement.OverageRate is > 0m and var rate)
            {
                yield return (nameof(AgreementEntitlement.OverageRate), rate);
            }

            if (entitlement.TopUp is { Price: > 0m } topUp)
            {
                yield return (nameof(EntitlementTopUp.Price), topUp.Price);
            }
        }
    }
}
