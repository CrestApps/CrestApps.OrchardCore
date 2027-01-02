---
name: crestapps-rate-limits
description: >
  Adds or changes a request limit or an attempt limit in CrestApps.OrchardCore: a request group of Orchard Core's
  Rate Limits on a route (WithRateLimitGroup or [RateLimitGroup], a built-in limit with AddClientGroupRateLimit in a
  startup that requires the Rate Limits feature, a JSON 429 with AddJsonRejectionHandler), or an attempt policy of the
  platform IAttemptLimiter (AddAttemptPolicy, AcquireAsync, RecordFailureAsync, PeekAsync, ResetAsync) for counting
  payments, declines, wrong codes, sign-in codes or lookups by network, user or key. Covers ClientNetworkKey, the
  card-testing gate, IsCardNotPresent, configuration overrides under CrestApps_Throttling:AttemptPolicies, and the
  architecture test that fails when a guest-reachable commerce endpoint has no group. Use whenever a route can be
  called by a guest or another site, moves money, or checks a secret, and before writing any counter or 429 response.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# CrestApps rate limits

There are two layers, and one owner for each. Never write another counter, cache-backed limiter or 429 response.

| Layer | Use it for | Owner |
| --- | --- | --- |
| **Request group** | How often a route can be called, per client and window | Orchard Core's Rate Limits feature; the built-in limit is registered by the module that owns the route |
| **Attempt policy** | Counting something that matters across routes and nodes: payments begun, declines, wrong codes, sign-in codes, lookups | `IAttemptLimiter` (`CrestApps.OrchardCore.Abstractions`, implemented in `CrestApps.OrchardCore.Core/Throttling`) |

## A request group on a route

1. Add the group name as a constant in the owner's constants class (lower-case kebab case, such as `checkout-quote`).
2. Tag the route and give it a stable name:

   ```csharp
   group.MapPost("checkout/{id}/shipping-rates", QuoteAsync)
       .AllowGuests()
       .WithRateLimitGroup(ShippingConstants.RateLimitGroups.Quote)
       .WithName("QuoteCheckoutShipping");
   ```

   An MVC action uses `[RateLimitGroup(...)]` and `[HttpPost("...", Name = ...)]`.
3. Register the built-in limit in a startup that only runs with the Rate Limits feature:

   ```csharp
   [RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
   public sealed class RateLimitsStartup : StartupBase
   {
       public override void ConfigureServices(IServiceCollection services)
           => services.Configure<RateLimitsOptions>(options => options
               .AddClientGroupRateLimit(ShippingConstants.RateLimitGroups.Quote, 30, TimeSpan.FromMinutes(1))
               .AddJsonRejectionHandler("QuoteCheckoutShipping"));
   }
   ```

   `networkOnly: true` counts a signed-in user by network too (payments, lookups, webhooks). Two modules may register
   the same group; the first registration stands. The limit is listed read-only under **Tools › Rate Limits**.
4. API routes get `AddJsonRejectionHandler(routeNames)` (problem+json with `Retry-After`).

`EndpointRateLimitGroupTests` (in `tests/CrestApps.OrchardCore.Commerce.IntegrationTests`) boots a site with every feature of
the Commerce, Payment Providers and Subscriptions categories enabled and reads the tenant's endpoint data source. It fails
when a non-admin minimal API, a non-GET MVC action or a listed secret-checking page of one of those modules carries no
`IRateLimitGroupMetadata` and is not on its shrink-only allowlist.

## An attempt policy

```csharp
services.AddAttemptPolicy("gift-card-code", permitLimit: 10, window: TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(10));
```

- `AcquireAsync(policy, key)` counts an attempt and refuses at the limit (an allowed result went ahead, the last permit
  included).
- `RecordFailureAsync(policy, key)` counts a failure and blocks the key for `blockDuration` at the limit. For codes:
  `PeekAsync` before the lookup, `RecordFailureAsync` on a miss, so a buyer who types the right code is never counted.
- `ResetAsync` clears a key (a policy with `resetOnSuccess`).
- A policy that isn't registered throws; a `PermitLimit` of 0 turns one off.
- A lock that can't be taken refuses. Keys are hashed and carry the tenant's name.
- Operators override any policy by name under `CrestApps_Throttling:AttemptPolicies:{name}`; call
  `AddAttemptPolicyOverrides(shellConfiguration.GetSection(AttemptLimitOptions.SectionName))` once in the owner's startup.

Keys: `ClientNetworkKey.NetworkOnly(httpContext)` (IPv4, or the /64 of IPv6), `ClientNetworkKey.From(httpContext)` (the
user, else the network), or an id such as a checkout's or a user's. `ClientNetworkKey` is the only place an address
becomes a key; never log or store a raw address, e-mail or code.

What a guest starts (a checkout, a quote, a booking) is counted with `limiter.AcquireForShopperAsync(policy, httpContext)`:
by network, or, behind a private proxy whose forwarded address no one applied, by account for a signed-in shopper and not
at all for a guest. When nobody may go without a limit, as on a form that takes a time or sends an e-mail, use
`limiter.AcquireForShopperAndSharedNetworkAsync(policy, sharedNetworkPolicy, httpContext)`: the second policy also counts
the address those visitors share (a loopback or private one, or none over a Unix socket). That can be the whole site, so
give it a much higher limit, and document both. The group limit of such a route is
`AddNetworkGroupRateLimit(group, permitLimit, sharedNetworkPermitLimit, window)`.

When something tells those guests apart, count it too. Make the key with
`ClientNetworkKey.ForShopperOrSharedNetwork(httpContext, guestKey)`: it names the shopper (their account, or what
`guestKey` says, such as `ClientNetworkKey.ForCheckoutId(checkoutId)`) and the shared address. Pass the key on to a service
as it is, and count with it:

- Attempts: `limiter.AcquireForShopperAndSharedNetworkAsync(policy, sharedNetworkPolicy, key)`.
- Failures only, such as wrong codes: `PeekForShopperAndSharedNetworkAsync` before the lookup and
  `RecordFailureForShopperAndSharedNetworkAsync` on a miss, under the lock of `TryAcquireAttemptLockAsync(policy, key)`
  (`CheckoutCouponService.FindCodeAsync`).
- `signedInByUser: true` counts a signed-in customer by their account alone, so guests never use up what they have.

Register the second policy with `AddSharedNetworkAttemptPolicy(name, shopperPolicy, permitLimit, window)`, and with
`countsFailures: true` for wrong codes: a store that raised or turned off the first one isn't refused by the second. Its
refusal lasts until its window ends and hits everybody there, so the window is no longer than the first policy holds one
back for.

For a group limit use `AddShopperGroupRateLimit(group, permitLimit, sharedNetworkPermitLimit, window, getKey)`, and never
give it a `guestKey` from the route: nothing was looked up yet, so a made-up id would get a limit, and memory, of its own.

A page that a person posts answers an attempt policy's refusal with the page, never with JSON: call
`ThrottlingServiceCollectionExtensions.SetTooManyRequests(httpContext, retryAfter)` (the 429 status and `Retry-After`), add
an error that says when to try again (`GetMinutesToWait(retryAfter)`, with `S.Plural` or `T.Plural`), and show the form again
with what was typed (`BookingPagesController`, `QuotesController`). Draw the message in the MVC view around a shape a theme can
override, not in the shape. A post from another module's page asks that module for it (`ICartPageBuilder`). When a script
sends the form, `WriteTooManyRequestsAsync(httpContext, retryAfter, message)` gives it the sentence to show. A group limit
refuses before the action runs: the route's rejection handler answers, or else Orchard Core's own `429` page when its
Diagnostics feature is on, and an empty `429` without it.

## Payments

- A payment provider where the buyer types a card online sets `PaymentProviderCapabilities.IsCardNotPresent = true`;
  only those are counted and stopped by the card-testing protection (`PaymentVelocityGate`, `PaymentDeclineRecorder`).
- A begin-payment endpoint passes `BeginPaymentOptions.ClientNetworkKey`; a staff or server-side charge leaves it empty.
- A new place that marks an attempt failed calls `IPaymentDeclineRecorder.RecordAsync` once, on the transition
  (`PaymentDeclineRecorder.IsNewDecline`).

## Behind a proxy

Every limit counts by address, so a site behind a proxy must enable Orchard Core's Reverse Proxy feature and trust only
its own proxies (see the `orchardcore-reverse-proxy` skill); the store setup guide's **Protect payments** step warns
when it isn't. Several servers need a shared cache and lock (Redis) for the counters to hold across nodes.

Docs: `src/CrestApps.Docs/docs/modules/commerce-rate-limits.md`.
