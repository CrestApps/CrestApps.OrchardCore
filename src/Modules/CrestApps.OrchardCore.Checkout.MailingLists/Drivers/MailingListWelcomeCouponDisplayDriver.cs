using CrestApps.Core;
using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.Checkout.MailingLists.ViewModels;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Drivers;

/// <summary>
/// The Welcome coupon card of the mailing list editor: the template coupon, the code prefix, how long a code works,
/// when it is issued and who delivers it, kept in the list's properties. <see cref="Services.MailingListWelcomeCouponSettingsValidator"/>
/// checks them, for the editor and recipes alike.
/// </summary>
internal sealed class MailingListWelcomeCouponDisplayDriver : DisplayDriver<MailingList>
{
    private static readonly LocalizationSource _welcomeCouponSource = LocalizationSource.Create<MailingListWelcomeCouponDisplayDriver>("Welcome coupon");

    private readonly ICouponStore _coupons;

    internal readonly IStringLocalizer S;

    public MailingListWelcomeCouponDisplayDriver(
        ICouponStore coupons,
        IStringLocalizer<MailingListWelcomeCouponDisplayDriver> stringLocalizer)
    {
        _coupons = coupons;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gives the card its own field prefix, so its fields (such as <c>IsEnabled</c>) never share a name with the list's own.
    /// </summary>
    /// <param name="model">The list being edited.</param>
    /// <param name="htmlFieldPrefix">The prefix of the editor.</param>
    protected override void BuildPrefix(MailingList model, string htmlFieldPrefix)
    {
        Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? "WelcomeCoupon" : $"{htmlFieldPrefix}.WelcomeCoupon";
    }

    public override IDisplayResult Edit(MailingList list, BuildEditorContext context)
        => Initialize<MailingListWelcomeCouponViewModel>("MailingListWelcomeCoupon_Edit", async model =>
        {
            var settings = list.TryGet<MailingListWelcomeCoupon>(out var kept) && kept is not null ? kept : new MailingListWelcomeCoupon();
            var couponId = (await WelcomeCoupons.FindAsync(_coupons, settings))?.ItemId ?? settings.CouponId;

            model.IsEnabled = settings.IsEnabled;
            model.CouponId = couponId;
            model.Prefix = settings.Prefix;
            model.ValidForDays = settings.ValidForDays;
            model.Timing = settings.Timing;
            model.Delivery = settings.Delivery;
            model.Coupons = [.. (await _coupons.GetAllAsync())
                .Where(coupon => !coupon.IsAutomatic)
                .OrderBy(coupon => coupon.Code, StringComparer.OrdinalIgnoreCase)
                .Select(coupon => new SelectListItem(
                    string.IsNullOrWhiteSpace(coupon.Description) ? coupon.Code : $"{coupon.Code} ({coupon.Description})",
                    coupon.ItemId,
                    coupon.ItemId == couponId))];
        }).Location(l => l.Zone("Content", "20").Card(_welcomeCouponSource, "50"));

    public override async Task<IDisplayResult> UpdateAsync(MailingList list, UpdateEditorContext context)
    {
        var model = new MailingListWelcomeCouponViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var prefix = string.IsNullOrWhiteSpace(model.Prefix) ? null : model.Prefix.Trim().ToUpperInvariant();
        var couponId = string.IsNullOrWhiteSpace(model.CouponId) ? null : model.CouponId;
        var coupon = couponId is null ? null : await _coupons.FindByIdAsync(couponId);

        list.Put(new MailingListWelcomeCoupon
        {
            IsEnabled = model.IsEnabled,
            CouponId = couponId,
            CouponCode = coupon?.Code,
            Prefix = prefix,
            ValidForDays = model.ValidForDays,
            Timing = Enum.IsDefined(model.Timing) ? model.Timing : MailingListCouponTiming.AfterVerification,
            Delivery = Enum.IsDefined(model.Delivery) ? model.Delivery : MailingListCouponDelivery.Email,
        });

        return Edit(list, context);
    }
}
