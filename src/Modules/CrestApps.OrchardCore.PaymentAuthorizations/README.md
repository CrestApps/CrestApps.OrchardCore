# Payment Authorizations

Keeps a payer's signed permission to charge a saved bank account or card, and says whether a charge is allowed.

- Staff, or a module through `IPaymentAuthorizationService`, ask a payer to sign what may be charged: what it covers, the
  most one payment may take, how often and until when. The payer signs with
  [Signatures](https://orchardcore.crestapps.com/docs/modules/signatures), on a phone or a computer.
- The authorization keeps the exact text that was signed, its version and its SHA-256. It never holds an account or card
  number, only a reference to the saved method and its last four digits.
- A module that charges calls `ReserveAsync` right before it sends the charge. This block counts the charges, so two at
  once can't both use the last one of a period. It never charges anything itself.
- Payers see, sign and revoke their authorizations on their own page, and get a copy by notification or e-mail.
- The built-in texts are drafts: review them with your attorney before you ask anyone to sign.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/payment-authorizations).
