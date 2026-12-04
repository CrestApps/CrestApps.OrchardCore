using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.MailingLists;
using CrestApps.OrchardCore.MailingLists;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Checkout for Mailing Lists",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = CheckoutMailingListsConstants.Features.WelcomeCoupon,
    Name = "Mailing List Welcome Coupon",
    Description = "Gives each new address of a mailing list a one-time code of a Checkout coupon, at sign-up or once the address is verified, delivered by e-mail or by the list's provider.",
    Category = "Commerce",
    Dependencies =
    [
        CheckoutConstants.Features.Area,
        MailingListsConstants.Features.MailingLists,
    ]
)]
