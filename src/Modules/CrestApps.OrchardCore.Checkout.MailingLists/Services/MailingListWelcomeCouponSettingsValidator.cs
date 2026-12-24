using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CrestApps.Core;
using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Services;

/// <summary>
/// Checks a list's welcome coupon (<see cref="MailingListWelcomeCoupon"/>) while it is on: the coupon the codes come
/// from, the code prefix and how long a code works. The list's own rules call it, so the editor and recipes check the
/// same set.
/// </summary>
internal sealed partial class MailingListWelcomeCouponSettingsValidator : IMailingListSettingsValidator
{
    /// <summary>The most days a welcome code can work.</summary>
    internal const int MaxValidForDays = 3_650;

    private readonly ICouponStore _coupons;
    private readonly IMailingListProviderResolver _providers;

    internal readonly IStringLocalizer S;

    public MailingListWelcomeCouponSettingsValidator(
        ICouponStore coupons,
        IMailingListProviderResolver providers,
        IStringLocalizer<MailingListWelcomeCouponSettingsValidator> stringLocalizer)
    {
        _coupons = coupons;
        _providers = providers;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ValidationResult>> ValidateAsync(MailingList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);

        var errors = new List<ValidationResult>();

        if (!list.TryGet<MailingListWelcomeCoupon>(out var settings) || settings is not { IsEnabled: true })
        {
            return errors;
        }

        // A list deployed from another site finds the coupon by its code, as the coupon has another id here.
        if (await WelcomeCoupons.FindAsync(_coupons, settings, cancellationToken) is not { IsAutomatic: false })
        {
            errors.Add(new ValidationResult(S["Choose the coupon the welcome codes are issued from."], [nameof(MailingListWelcomeCoupon.CouponId)]));
        }

        if (settings.Prefix is not null && (settings.Prefix.Length > CheckoutConstants.MaxCouponCodePrefixLength || !PrefixPattern().IsMatch(settings.Prefix)))
        {
            errors.Add(new ValidationResult(S["The prefix holds up to {0} letters, digits and dashes.", CheckoutConstants.MaxCouponCodePrefixLength], [nameof(MailingListWelcomeCoupon.Prefix)]));
        }

        if (settings.ValidForDays is < 1 or > MaxValidForDays)
        {
            errors.Add(new ValidationResult(S["A code works between 1 and {0} days, or leave it empty to follow the coupon's end.", MaxValidForDays], [nameof(MailingListWelcomeCoupon.ValidForDays)]));
        }

        // The provider sends the code only when it keeps it as a profile field of this list (for Mailchimp, the code mapped
        // to a merge field); otherwise the code would be neither pushed nor e-mailed.
        if (settings.Delivery == MailingListCouponDelivery.Provider
            && _providers.Resolve(list)?.MapsProfileField(list, CheckoutMailingListsConstants.ProfileFields.WelcomeCode) != true)
        {
            errors.Add(new ValidationResult(S["Only a list whose provider keeps the welcome code, such as Mailchimp with an audience chosen and the code mapped to a merge field, can let its provider send the code."], [nameof(MailingListWelcomeCoupon.Delivery)]));
        }

        return errors;
    }

    [GeneratedRegex("^[A-Z0-9-]+$")]
    private static partial Regex PrefixPattern();
}
