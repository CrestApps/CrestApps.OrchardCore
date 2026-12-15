# Checkout for Mailing Lists

Checkout coupons for mailing lists. The **Mailing List Welcome Coupon** feature gives each new address of a mailing list a one-time code of a Checkout coupon, once per list and address, ever: at sign-up or once the address is verified, e-mailed by the site or sent by the list's provider. Mailing Lists knows nothing of coupons; this module plugs into its neutral seams (a member observer, a card on the list editor, and the welcome offer that the confirmation page and the e-mails show).

## Features

| Feature | Feature ID | Purpose |
| --- | --- | --- |
| Mailing List Welcome Coupon | `CrestApps.OrchardCore.Checkout.MailingLists` | A **Welcome Coupon** card on the mailing list editor and a one-time code of a Checkout coupon for each new address, once per list and address, ever. |

## Dependencies

- Checkout (`CrestApps.OrchardCore.Checkout`), where coupons live.
- Mailing Lists (`CrestApps.OrchardCore.MailingLists`).

With only one of them on, no coupon option appears anywhere.

## Documentation

- [Mailing Lists: welcome offers](https://orchardcore.crestapps.com/docs/modules/mailing-lists#welcome-offers)
- [Welcome Coupon](https://orchardcore.crestapps.com/docs/user-manual/mailing-lists/welcome-coupon)
