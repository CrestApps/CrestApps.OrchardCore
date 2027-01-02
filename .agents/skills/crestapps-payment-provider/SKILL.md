---
name: crestapps-payment-provider
description: >
  Skill for adding a payment provider (a gateway, a local payment method, a bank or crypto rail) to the
  CrestApps.OrchardCore Checkout, in this repository or in a separate module or NuGet package of your own. Covers
  ICheckoutPaymentProvider (BeginAsync, VerifyAsync, CancelAsync and VoidOnly), PaymentProviderCapabilities, the optional
  contracts (availability, description, refunds, recurring billing, saved payment methods, card setup, client
  configuration for the commerce API, gateway mode), the payment step panel and checkoutPayment.register, hosted
  redirects, webhooks with IPaymentResolutionService, money that arrives late or matches no order with
  IPaymentIssueRecorder, amounts and currencies, wiring and tests. Use whenever the request is to "add a payment
  provider", "add a payment gateway", "accept PayPal, Square, Adyen, crypto or another payment method at checkout",
  implement ICheckoutPaymentProvider, or change how a provider takes, checks or cancels a payment.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Adding a payment provider

The Checkout owns the payment step, the payment attempt ledger, reconciliation and completion. A **provider** only talks to the gateway. It can live in any module that references the libraries below, so a provider doesn't have to be part of this repository.

Read first; they are authoritative:

- `src/CrestApps.Docs/docs/modules/checkout.md`: "Payment providers", "The durable payment ledger", "Payments that take days, and answers that never come" and "Extending checkout".
- `src/Abstractions/CrestApps.OrchardCore.Checkout.Abstractions/Services/ICheckoutPaymentProvider.cs` and the context and result types beside it. Their XML comments are part of the contract.
- `src/Modules/CrestApps.OrchardCore.Checkout/Services/TestCheckoutPaymentProvider.cs`: every capability in one small class, with no gateway behind it.
- `src/Modules/CrestApps.OrchardCore.Checkout.BankDebits`: a provider in a module of its own, with a panel and a payment that takes days.
- `src/Modules/CrestApps.OrchardCore.Stripe`: a card gateway with webhooks, saved cards and recurring billing.

## Module layout

Reference `CrestApps.OrchardCore.Checkout.Abstractions` (contracts). Add `CrestApps.OrchardCore.Checkout.Core` only for what lives there, such as `PaymentResolutionOptions`. The payment attempt and payment issue types come from `CrestApps.OrchardCore.Transactions.Abstractions`, and amounts from `CrestApps.OrchardCore.Payments.Abstractions`. In this repository a module also references the Checkout module project with `PrivateAssets="none"`, to carry the feature dependency only; never use a type from it.

The feature depends on `CheckoutConstants.Features.Area`. Depend on `TransactionsConstants.Features.Area` too when staff must see your payment issues, because that feature has the **Payment issues** page.

```csharp
services.AddScoped<AcmePaymentProvider>();
services.AddScoped<ICheckoutPaymentProvider>(sp => sp.GetRequiredService<AcmePaymentProvider>());
services.AddScoped<ICheckoutPaymentRefundProvider>(sp => sp.GetRequiredService<AcmePaymentProvider>()); // Only with refunds.
services.AddDisplayDriver<CheckoutFlowPaymentMethod, AcmePaymentMethodDisplayDriver>();
```

## The three operations

Every call is about a `PaymentAttempt` that is saved before you are asked. Use `attempt.IdempotencyKey` with the gateway, and send `attempt.ItemId` to it as metadata when it can keep some, so a notice can name the payment.

Charge `attempt.ExpectedAmount + attempt.ExpectedTaxAmount` in `attempt.Currency`. A changed total makes a new attempt with a new key, and the old one is marked `IsSuperseded`.

### BeginAsync

- Be idempotent on the key: a second call returns the same remote payment, never another.
- Return `PaymentBeginResult.Success(reference)` with the gateway's reference. Add `ClientSecret` for your panel, or `RedirectUrl` to send the buyer to a hosted page or a page of your own.
- `Failure(message)` only when nothing can have been taken. `Decline(message, reference)` when the gateway refused the money. `Unresolved(message, reference)` when you can't tell, such as a time-out, a server error, a wrong API key or a rate limit.
- `context.ProviderData` comes from the browser, except the server-only keys of `CheckoutPaymentDataKeys`. Check every value.
- `context.ReturnUrl` and `context.CancelUrl` come from the browser too. Never redirect to them or render them from a page of your own without checking them; build the address from `CheckoutConstants.RouteNames.Confirmation` instead.

### VerifyAsync

This is the only source of truth. A webhook or a return from a hosted page is a hint, so ask the gateway here.

| The gateway says | Return |
| --- | --- |
| Paid | `Succeeded`, with a `TransactionId` that is unique to that payment, and `ReportsAuthoritativeAmount = true` with `Amount` (without tax), `TaxAmount`, `Currency` and `GatewayMode` |
| Accepted and settling, and nobody can still be paying in a browser | `Processing` |
| Nothing yet, and only the payer can move it | `Unknown` with `AwaitsPayer = true` |
| It couldn't be asked | `Unknown` with `CouldNotCheck = true` |
| Refused, canceled or ran out of time | `Failed`, with `FailureReason` and `FailureKind`; set `EndedWithoutDecline` when no card or account was refused |

- With `ReportsAuthoritativeAmount`, a lower amount or another currency is not accepted and the checkout stays unpaid. Report what was really taken.
- A gateway that charges in another unit (another currency, a token, a crypto coin) keeps the quote with the invoice amount and currency, and reports those when exactly the quoted amount arrived. Keep the quote in your own store, keyed by the attempt.
- `CheckoutReconciliationService` calls this from the checkout page and from a background task. A finished attempt (`Succeeded`, `Failed`, `Canceled`, `Returned`) and a superseded one are not asked again.

### CancelAsync

- `VoidOnly` must always be honored: never give money back, answer `PaymentCancelResult.Pending()` when the payment was taken, is being processed or can't be checked, and `Success()` only once nobody can finish it.
- `OnlyIfUnpaid` is stricter: cancel only a payment that took nothing and waits for the payer.
- `Failure(message)` when the gateway refused to cancel.

## Capabilities

Say only what you implement. `PaymentProviderCapabilityTruthfulnessTests` checks the refund flag of every provider in this repository.

| Capability | What it promises |
| --- | --- |
| `SupportsOneTimePayments` | A single charge. Without it the provider is not offered for one. |
| `SupportsRecurringPayments` | Also implement `ICheckoutRecurringPaymentProvider` under the same key. |
| `SupportsCombinedOneTimeAndRecurring` | Both in one checkout. |
| `SupportsHostedCheckout` | The buyer pays on another page. |
| `SupportsEmbeddedElements` | The buyer pays on the checkout page. A down payment of an installment plan needs this and saved payment methods. |
| `SupportsRefunds` | Also implement `ICheckoutPaymentRefundProvider`. Without it a refund is left for staff to settle by hand. |
| `SupportsSavedPaymentMethods` | Also implement `ICheckoutSavedPaymentMethodProvider`, and honor `SavePaymentMethod` and `OffSession` of `CheckoutPaymentDataKeys`. |
| `CollectsTaxDynamically` | The gateway works out tax itself. |
| `DefersPayment` | A promise to pay, not money. It can't settle an existing balance. |
| `IsCardNotPresent` | A card typed online, so declines count toward the card-testing protection. |
| `AcceptsDelegatedCredentials`, `AcceptsExternalAuthentication` | Payments an AI agent brings; see the `crestapps-agentic-commerce` skill. |

## Optional contracts

| Contract | Use it to |
| --- | --- |
| `ICheckoutPaymentProviderAvailability` | Hide the provider from a checkout, such as while it isn't configured. The engine refuses it too. |
| `ICheckoutPaymentProviderDescription` | Show a line under the name on the payment step. |
| `ICheckoutPaymentMethodSetupProvider` | Keep a payment method without a payment. |
| `ICheckoutPaymentClientConfigurationProvider` | Give a headless app what its SDK needs, over the commerce API. |
| `ICheckoutGatewayModeProvider` | Say whether the gateway is in test or live mode. |

## The payment step

Add an `IDisplayDriver<CheckoutFlowPaymentMethod>` whose shape is placed in `Content` and grouped with `.OnGroup(Key)`. A panel that needs the browser registers a handler:

```cshtml
<script at="Foot" depends-on="checkout-payment">
    checkoutPayment.register('Acme', {
        prepare: async function () { return { 'acmeToken': '...' }; }, // Or false to stop, having shown why.
        confirm: async function (step) { return true; } // Runs when the step requires an action.
    });
</script>
```

The page then asks the server until the checkout is settled, so the handler never decides that a payment succeeded. A provider that only redirects needs no script. Follow "Front-End Theme" and "UI Text Casing" in `AGENTS.md`.

## Notices from the gateway

Verify the signature, then call `IPaymentResolutionService` (`ClearedAsync`, `FailedAsync`, `ReturnedAsync`) with the attempt's ID, or your provider key and its reference. Answer an error unless the result `IsHandled`, so the gateway delivers the notice again. Give every route a guest can call a rate limit; see the `crestapps-rate-limits` skill. A gateway whose payments take days sets `PaymentResolutionOptions.SettlingAfterByProvider`.

## Money nothing expects

Money can arrive for a quote that ran out, in the wrong amount, twice, or for an attempt that is already finished. The checkout doesn't look at those again, so a provider that can receive them runs its own `IBackgroundTask` and records each one with `IPaymentIssueRecorder`, once:

```csharp
await _issues.RecordAsync(new PaymentIssue
{
    Kind = "AcmeUnmatchedPayment",
    Title = S["Money arrived that matches no order"],
    Message = S["Send the money back, or record it on the order it belongs to."],
    ProviderKey = Key,
    ProviderReference = transferId,
    Amount = amount,
    Currency = currency,
}, cancellationToken);
```

Set `Title` for a kind of your own. Without it the row says only that a payment operation failed. Texts are stored as written, in sentence case.

## Settings and secrets

Put the provider's settings in a site settings driver, protect secrets with `IDataProtector`, and make the provider unavailable until it is configured. Never log a secret or a full account number. Show times with `ILocalClock`.

## Tests

- Test against a fake of the gateway, never the real one: idempotent begin, each row of the `VerifyAsync` table, `VoidOnly`, refunds twice with one key, a notice delivered twice and out of order, and late or wrong amounts.
- `tests/CrestApps.OrchardCore.Tests/Checkout/VoidOnlyCancellationTests.cs` shows the cancel cases.
- In this repository a screen also needs a Playwright journey; see "UX Review and Browser Testing" in `AGENTS.md`, and reference the module from the unit test project so the architecture tests see it.
- Document the module in its README and in `src/CrestApps.Docs`, including what it can't do.
