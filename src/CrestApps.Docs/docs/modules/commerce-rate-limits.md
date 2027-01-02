---
sidebar_label: Rate limits and card testing
sidebar_position: 12
title: Rate limits and card-testing protection
description: How the commerce modules limit payment, code and lookup routes, stop card testing, and how to tune the limits.
---

Card testers run stolen card numbers through a store's checkout to learn which ones work, and guessers try discount and gift
card codes. The commerce modules defend against both in two layers, each with one owner:

| Layer | What it counts | Needs | Where you see it |
| --- | --- | --- | --- |
| **Attempt policies** (always on) | Declined card payments, payments begun, wrong codes, order lookups, by network, customer, checkout or store | Nothing; counters live in the distributed cache | Payment issues, logs and the `crestapps.throttling.refusals` metric |
| **Request groups** (Payment Rate Limits feature) | Requests to a route, per client, per window | Orchard Core's Rate Limits feature (enabled with it) | **Tools › Rate Limits** |

## The card-testing protection

Every store has it, with or without the Payment Rate Limits feature. It applies to payment methods where the buyer types a
card online (Stripe, and the Test payments provider); a card reader, cash, a cheque or Pay Later is never stopped.

- A network (an IPv4 address, or the /64 of an IPv6 address) with **5 declined card payments in 30 minutes** can't begin
  another card payment for 30 minutes.
- A signed-in customer with **5 declines in an hour** is stopped for an hour, from any network.
- One checkout can begin **8 payments in 24 hours**.
- When card payments are declined **30 times in 10 minutes across the store**, from any number of networks, the store's
  choice under **Settings › Commerce › Checkout › Payment protection** applies for 30 minutes:
  - *Record a payment issue only* (the default);
  - *Ask guests to sign in to pay by card*;
  - *Pause card payments for guests*.
  Signed-in customers whose earlier checkout captured a card payment pay as usual; a checkout completed with Bank Transfer,
  Cash on Delivery, Pay Later or for nothing doesn't count, since a card tester completes those for free. With either of the last two choices, an
  account that has never completed a checkout can't pay by card meanwhile, since card testers open accounts for free.

A stopped buyer reads *We can't take another payment attempt right now. Please try again later or use another way to pay.*
The provider is never asked to charge the card.

A payment begun from a loopback or private address (IPv4 10/8, 172.16/12, 192.168/16, 127/8, 169.254/16, 100.64/10; IPv6
::1, fc00::/7, fe80::/10) is never counted or blocked per network: that address is a proxy or load balancer whose forwarded address no
one applied, whether or not it adds `X-Forwarded-For`, so every buyer behind it shares it. The checkout remembers this
from the begin, so a decline reported later is judged the same way. The customer, per-payment, agent platform and
store-wide limits still apply. `payment-begin-network` and `payment-status-network` then count each checkout by itself,
`payment-begin-proxy` counts the checkouts behind such a proxy that begin a card payment together, with a much higher limit, and
`checkout-start-network` counts only signed-in shoppers, each by their account
(see [behind a proxy](#behind-a-proxy-a-load-balancer-or-a-cdn)). It is decided from the connection's own address
alone: a request from a public address is counted as usual whatever headers it sends, and no header can switch the
per-network block on or off.

The first decline that stops a network or a customer records a **Suspected card testing** payment issue, and the store-wide
limit records **Card declines across the store**. With Orchard Core's **Audit Trail** feature on, each first block is also
recorded as a **Card payments blocked** event (category **Payment protection**) with the policy, who was blocked (a network
masked to its /24, or its IPv6 /64; never the address), the number of declines and how long the block lasts. The event never
keeps the request's address, whatever the Audit Trail's address setting says. A decline from a network or customer that is already stopped counts against nothing more: it doesn't add to the store-wide count, so one address can't raise the store-wide action alone. Both are listed under **Commerce › Payment issues**. Check the payment
provider's dashboard for the declines, and consider turning on the stronger store-wide action while it lasts.

Each decline is counted once: when its payment attempt becomes failed, whether the provider said so at once or when the
reconciliation sweep asked, and, for a provider that confirms the card in the browser (Stripe), each time its webhook
reports a failed confirmation, including the declined first invoice of a subscription. An event Stripe delivers again is
not counted again. A buyer can try several cards against one Stripe payment, so the payment is canceled at Stripe and the
buyer must begin a new one, which the card-testing gate can refuse, after three failed confirmations, or at the first
failed confirmation once the network or the customer is blocked. When one payer is first blocked, a signed-in customer
or one agent platform's buyer, the decline that blocks them also cancels their other live payments (up to 20 checkouts,
after the request was answered), so client secrets they opened before the block take no more cards. A blocked network
or agent platform only refuses new payments: many buyers can share an address or a platform, and one buyer's declines
never cancel another buyer's payment. Only a payment that is still waiting for a card is
canceled: one the buyer has paid, or is authenticating, is left alone and never refunded by this protection. A
subscription's open first invoice is voided with it. A saved card charged without the buyer (a renewal, a staff charge)
is never counted.

## Attempt policies

Each policy has a name, and can be changed without a deployment in the tenant's configuration under
`CrestApps_Throttling:AttemptPolicies:{name}` (`PermitLimit`, `Window`, `BlockDuration`, `ResetOnSuccess`), whichever module
registered it. Times are read as `hh:mm:ss` in any culture, and a `Window` of zero is ignored. A `PermitLimit` of 0 turns a
policy off.

| Policy | Default | Counts |
| --- | --- | --- |
| `payment-begin-network` | 30 per 10 minutes | Payments begun from one network, or on one checkout behind a private proxy no one applied |
| `payment-begin-site` | 120 per 10 minutes | Payments begun from one IPv6 site (the /48), so a holder rotating through its /64 networks gets no fresh budget; an IPv4 caller counts against `payment-begin-network` only |
| `payment-begin-proxy` | 120 per 10 minutes | Checkouts that begin a card payment behind a private proxy whose forwarded address no one applied, across the store. A checkout counts once, and a signed-in customer who paid by card before isn't counted or stopped |
| `payment-begin-checkout` | 8 per 24 hours | Card payments begun on one checkout. A press refused because the store pauses card payments, or because `payment-begin-proxy` is used up, doesn't count |
| `payment-decline-network` | 5 per 30 minutes, then blocked 30 minutes | Declined card payments from one network |
| `payment-decline-site` | 15 per 30 minutes, then blocked 30 minutes | Declined card payments from one IPv6 site (the /48), so a holder rotating through its /64 networks gets no fresh budget; an IPv4 caller counts against `payment-decline-network` only |
| `payment-decline-customer` | 5 per hour, then blocked an hour | Declined card payments of one signed-in customer |
| `payment-decline-agent-platform` | 50 per 30 minutes, then blocked 30 minutes | Declined card payments of all the buyers of one agent platform |
| `payment-decline-store` | 30 per 10 minutes, then 30 minutes | Declined card payments across the store |
| `payment-decline-attempt` | 3 per payment, then the payment is canceled | Failed card confirmations of one payment (Stripe) |
| `payment-decline-event` | 1 per event within 3 days | Stripe failure events counted, so a redelivery counts nothing |
| `payment-status` | 120 per 5 minutes | Status polls per network of a checkout the caller owns |
| `payment-status-network` | 600 per 5 minutes | Status polls per network, whatever checkout they name, counted before the checkout is looked up; per checkout behind a private proxy no one applied |
| `checkout-start-network` | 60 per hour | Checkouts started from one network by an order's or a transaction's pay link, the subscribe page, a cart checkout (page or API), a quote, a booking request or the store assistant's `startStoreCheckout` tool. A text, phone or email conversation with the assistant counts on its own, not by its provider's network, and a client that signs in with a key that acts as a role, or as an OpenID application, isn't counted here: **Open checkouts per platform** holds it. A customer who is signed in to the assistant with their account counts on their own, except when a store page's own assistant asks (WebMCP), which counts by the network as the cart does. Behind a private proxy no one applied, only signed-in shoppers are counted, each by their account |
| `booking-waitlist-join-network` | 60 per hour | Places asked for on a booking waitlist by one signed-in customer, or from one network by guests (Bookings), apart from the network's checkouts |
| `booking-waitlist-join-proxy` | 300 per hour | Places guests ask for on a booking waitlist from one loopback or private address, or from none, in place of the policy above (Bookings) |
| `scheduling-booking-network` | 10 per hour | Bookings customers make from one network on the public booking pages and in an AI chat, in one phone call with the AI, or by text or e-mail from one sender (Scheduling). From a loopback or private address, or none, only signed-in customers are counted, each by their account |
| `scheduling-booking-proxy` | 120 per hour | The same bookings from one loopback or private address, or from none: everybody's behind a private proxy no one applied. Also, counted apart, those from one address of an MCP or A2A client, a server API key or a workflow's AI task (Scheduling) |
| `bank-account-add` | 20 per 5 minutes | Bank accounts added for one party on the storefront (Checkout for Bank Debits) |
| `bank-account-check` | 20 per 5 minutes | Checks with small deposits asked for by one party (Checkout for Bank Debits) |
| `coupon-code` | 10 wrong codes per 10 minutes, then blocked 10 minutes | Wrong discount codes from one network. From a loopback or private address, or none, those of one signed-in customer or of one guest's checkout |
| `coupon-code-proxy` | 100 wrong codes per 10 minutes | Wrong discount codes from one loopback or private address, or from none, those tried with a discount link included |
| `coupon-code-agent-platform` | 100 wrong codes per 10 minutes, then blocked 10 minutes | Wrong discount codes of all the buyers of one agent platform |
| `agent-checkout-complete` | 30 per 5 minutes | Agent checkouts completed over MCP and A2A, per agent platform and network (Agentic Commerce); REST completions count against the request group of the same name instead, and here when the Rate Limits feature is off |

The Orders module adds these, and more for order lookups; the Customers module adds its own for guest orders and referral
links.

| Policy | Default | Counts |
| --- | --- | --- |
| `gift-card-code` | 5 wrong codes per 10 minutes, then blocked 30 minutes | Wrong gift card codes from one network. From a loopback or private address, or none, those of one signed-in customer or of one guest's checkout |
| `gift-card-code-proxy` | 50 wrong codes per 30 minutes | Wrong gift card codes from one loopback or private address, or from none |
| `order-create-account` | 5 per hour | Accounts asked for from an order's confirmation, and passwords sent from the e-mailed link, from one network. From a loopback or private address, or none, those for one e-mail address on an order, one new account (requests for accounts that aren't there count as one) or one signed-in customer |
| `order-create-account-proxy` | 120 per hour | The same, from one loopback or private address, or from none |

A policy whose name ends in `-proxy` counts everybody who comes from one loopback or private address, or from none. That can
be a proxy whose forwarded address no one applied, and so the whole store (see [behind a
proxy](#behind-a-proxy-a-load-balancer-or-a-cdn)). `coupon-code-proxy`, `gift-card-code-proxy`, `order-create-account-proxy`,
`booking-waitlist-join-proxy` and `scheduling-booking-proxy` are never stricter than the policy they stand beside. Raise
`coupon-code` to 500, or turn it off, and `coupon-code-proxy` follows, so that everybody behind the proxy together may do
what you allowed one network, unless you configure `coupon-code-proxy` itself. Shorten the time a network is stopped for, and
the `-proxy` policy gets the shorter window too, with its share of the attempts. A policy that follows like that holds
everybody to what you set for one network, so one shopper can use it up: configure the `-proxy` policy to allow more. When
you lower `coupon-code`, lower `coupon-code-proxy` too: it keeps its number. On a site for an office network without a proxy,
where each visitor has a private address of their own, set the `-proxy` policies to the numbers of one network.

**What a refused buyer sees.** Over `checkout-start-network`, the answer is the page the buyer was on, with an alert that says what wasn't started and in how many minutes to try again: the cart, the quote request, the request to book, a transaction's pay page and a plan's sign-up page, each with what the buyer typed or chose. An order's pay link has no page of its own, so it shows a small one with the message, a link to try again and one to the order. Over `booking-waitlist-join-network`, the message is under the waitlist's form, or on a page that leads back when the browser runs no scripts. The status is `429` with a `Retry-After` header each time. Scripts and API clients keep the problem+json answer: the commerce API, and a waitlist post with `Accept: application/json`.

An agent checkout (ACP or UCP) has no buyer address of its own, so its declined cards and wrong discount codes count against
the agent platform and the agent checkout together as the network: one platform's misuse never stops another, and one buyer's
declines or wrong codes don't stop the platform's other buyers. The platform as a whole also counts against the much higher
`payment-decline-agent-platform` and `coupon-code-agent-platform` limits. Every unregistered UCP platform counts as one
platform for these limits and for completing, whatever its profile's address: its id changes with that address, and a
new origin (a wildcard subdomain, another port) costs a caller nothing. Its buyers still count one by one, so one buyer's
block doesn't stop the others; together they share one platform budget, as they share the open checkouts they may keep.
The cost of that: one unregistered caller can use up the shared decline or discount code limit and so stop card payments,
or discount codes, for every unregistered platform for a while. Register a platform you trust to give it its own budget. An installment plan's down payment counts against the
network of the person who types the card.

```json
{
  "OrchardCore": {
    "Default": {
      "CrestApps_Throttling": {
        "AttemptPolicies": {
          "payment-decline-network": { "PermitLimit": 3, "BlockDuration": "01:00:00" }
        }
      }
    }
  }
}
```

## Request groups (Payment Rate Limits)

Enable **Payment Rate Limits** (Commerce). It enables Orchard Core's Rate Limits feature and registers built-in limits for
the groups below; each is listed read-only under **Tools › Rate Limits**, where an administrator can add a stricter
policy for the same group. A refused API call gets a `429` problem+json body with a `Retry-After` header.

| Group | Routes | Default |
| --- | --- | --- |
| `checkout-payment` | Beginning a payment, in the browser and over the API, and adding a saved payment method for a customer or an account | 30 per 5 minutes per network |
| `checkout-payment-status` | Payment status, completing a checkout | 60 a minute per client |
| `checkout-start` | Starting a checkout from the cart, the API or a subscription sign-up | 30 per 10 minutes per network |
| `checkout` | The checkout page and its steps, the page a transaction's pay link opens, the checkout API's reads and edits, and the changes to a customer's or an account's saved payment methods and bank accounts | 120 a minute per client |
| `checkout-code` | Applying a discount code or a gift card over the API, and the discount link | 20 per 5 minutes per client |
| `checkout-quote` | Quoting shipping rates (Shipping) | 30 a minute per client |
| `Cart` | The cart forms and API (Carts) | 120 a minute per client |
| `find-order` | Find my order, Track your order, and making an account from an order (Orders) | 10 per 10 minutes per network |
| `subscription-card` | The page where a subscriber changes the card of a subscription (Subscriptions) | 20 a minute per client |
| `subscription-plan-change` | Changing the plan of a subscription, by its subscriber (Subscriptions) | 20 a minute per client |
| `site-terms` | Accepting the terms of a site (Site Terms) | 20 a minute per client |
| `installment-payment` | An installment plan's down payment (Subscriptions) | 60 a minute per user |
| `agent-checkout`, `agent-checkout-complete` | The ACP and UCP routes, MCP and A2A (Agentic Commerce) | 120 a minute; completing over REST 30 per 5 minutes; per network. MCP and A2A complete on their one route, so their completions count against the `agent-checkout-complete` attempt policy instead, as REST ones do while this feature is off; raise both together |
| `payment-webhook` | The Stripe and EasyPost webhooks | 600 a minute per network |
| `download` | Download links (Downloads) | 60 a minute per client |
| `pos-payment` | Paying, refunding and moving cash in or out of the drawer at the till (Point of Sale) | 60 a minute per user |
| `order-refund` | Refunding and canceling an order over the API (Orders) | 30 a minute per user |
| `b2b-punchout` | Starting an OCI punchout with an account's key (Accounts B2B) | 10 a minute per network |
| `marketing-unsubscribe` | A campaign e-mail's unsubscribe page (Marketing) | 30 a minute per network |
| `booking-waitlist` | Joining a departure's waitlist (Bookings) | 10 per 10 minutes per network |
| `membership-people` | Adding and removing the people a membership covers (Memberships) | 30 a minute per user |

"Per client" counts a signed-in user by their account and a guest by their network.

A loopback or private address, or none, takes more requests where every guest behind a proxy would otherwise share the
number of one network: 200 per 5 minutes for `checkout-code`, 1,200 a minute for a transaction's pay page, 240 per 10 minutes
for making accounts from orders (counted apart from the order lookups there), and 50 per 10 minutes for `booking-waitlist`.
Signed-in customers count by their account, except in `booking-waitlist`, which counts everybody there together.

The setup guide's **Protect payments** step is done once the feature is on.

## Behind a proxy, a load balancer or a CDN

Every limit counts by the client's address, the always-on attempt policies included. Behind a proxy, every request comes
from the proxy's address unless the **Reverse Proxy** feature is on, forwards `X-Forwarded-For` (it forwards nothing by
default) and trusts the proxy; otherwise the whole store shares one limit. What that means depends on the proxy's address:

- **A loopback or private address**, such as a reverse proxy on the same server or network: starting a checkout, beginning a
  payment and asking for its status don't share the small limits meant for one network. A payment and its status are counted
  per checkout, a signed-in shopper's checkouts by their account, and a guest's checkouts not at all. The checkouts behind
  the proxy that begin a card payment also share one high limit, 120 per 10 minutes (`payment-begin-proxy`), so a card
  tester who starts a checkout for each card is held back. A checkout counts once, however often its buyer tries. Once the
  limit is reached, guests and customers who never paid by card here wait before they can start paying by card; Pay Later,
  a bank transfer and the like, and customers who paid by card before, are never counted or held back. Somebody who starts
  that many checkouts can still make new buyers wait, so apply the forwarded address. A store that takes more new card
  payments than that must apply it or raise the limit. The **Payment Rate Limits** feature's `checkout-payment`,
  `checkout-payment-status` and `checkout` limits count a guest by the checkout and a signed-in buyer by their account
  there, and `checkout-start` counts signed-in buyers only. The proxy is never blocked after
  declines either (see [the card-testing protection](#the-card-testing-protection)), which leaves card testing to the
  per-checkout, customer and store-wide limits. The public booking pages (Scheduling) take 120
  bookings an hour from the proxy (`scheduling-booking-proxy`), and 10 from each signed-in customer; a site that takes more
  must apply the forwarded address or raise the limit. Wrong discount and gift card codes are counted per checkout for a
  guest and per account for a signed-in customer, and accounts made from an order per e-mail address on it, so one shopper's tries don't
  stop another's. Everybody behind the proxy also shares a higher number for each: 100 wrong discount codes per 10 minutes, 50 wrong
  gift card codes per 30 minutes, and 120 account requests an hour. Guests share 300 places asked for on booking waitlists an
  hour. A store whose shoppers reach one of these numbers must apply the forwarded address, which gives each shopper a limit
  of their own, or raise the policy. Other limits per network, such as order lookups, are still shared by everyone.
- **A public address**, such as a CDN's: it can't be told from a buyer's, so the whole store shares 60 checkouts started per
  hour, 30 payments begun per 10 minutes and 10 self-service bookings per hour, and 5 declines block card payments for every
  buyer.

 The same goes for a headless storefront whose server calls
the commerce API for its buyers. Turn on Reverse Proxy, forward `X-Forwarded-For` and list only your own proxies before
upgrading; the **Protect payments** step warns whenever a request still carries `X-Forwarded-For`, which means no one
applied it.

## More than one server

The counters live in the tenant's distributed cache and are taken under its distributed lock. Across several servers, use
a shared cache and lock (Orchard Core's Redis features); otherwise each server counts on its own.

## For developers

- `IAttemptLimiter` (`CrestApps.OrchardCore.Throttling`) is the one attempt counter: `AcquireAsync` counts an attempt,
  `RecordFailureAsync` counts a failure and blocks at the limit, `PeekAsync` reads without counting and `ResetAsync`
  clears. Register a policy with `services.AddAttemptPolicy(name, permitLimit, window, blockDuration)`.
- `ClientNetworkKey` is the only place an address becomes a key.
- `AcquireForShopperAsync` counts a shopper by `ClientNetworkKey.ForShopper` and leaves out a guest who can't be told apart
  from the site's other visitors. Where nobody may go without a limit, `AcquireForShopperAndSharedNetworkAsync` also counts
  the address such visitors share, under a second policy with a much higher limit. `AddNetworkGroupRateLimit` does the same
  for a group limit.
- When the request names something that tells such guests apart, such as a checkout that is theirs, make the key with
  `ClientNetworkKey.ForShopperOrSharedNetwork(httpContext, guestKey)` and count with the key's own
  `AcquireForShopperAndSharedNetworkAsync`, or for what counts only when it fails with
  `PeekForShopperAndSharedNetworkAsync` and `RecordFailureForShopperAndSharedNetworkAsync`. Register the second policy with
  `AddSharedNetworkAttemptPolicy`, which keeps it at least as wide as the first. `AddShopperGroupRateLimit` takes such a key
  for a group limit.
- A page a person sees answers a refusal with the page: `ThrottlingServiceCollectionExtensions.SetTooManyRequests` sets the
  `429` status and the `Retry-After` header, and `GetMinutesToWait` gives the minutes the page tells them to wait.
  `WriteTooManyRequestsAsync` writes the JSON answer for scripts and API clients, with a message of your own when a script
  shows it to a person.
- `RateLimitsOptions.AddClientGroupRateLimit(group, permitLimit, window, networkOnly)` registers a built-in group limit,
  from a startup that requires the Rate Limits feature, and `AddJsonRejectionHandler(routeNames)` answers a refusal with
  JSON. Tag the route with `.WithRateLimitGroup(group)` or `[RateLimitGroup(group)]` and give it a route name.
- A payment provider that takes a card online sets `PaymentProviderCapabilities.IsCardNotPresent`.
- An architecture test fails when a commerce endpoint a guest can call has no group.
