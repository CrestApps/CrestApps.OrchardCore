# 09. Payment and permission attack tests

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b, PR #1319 at 5e474404, PR #1558 and PR #1706 (92ba0cf9) at their heads on that date.

This project delivers test suites that attack every path that moves money and every way into the site: several servers on one database, failures at every step, repeated and late payment notices, launch-day rushes, and callers who are not allowed. It is for the maintainer and for every site that takes payments with these modules. It also builds the seeded simulation kit (shared work S2) that projects 07 and 12 build on and others borrow from. The maintainer's decision: agreed, attack every payment and permission path to find double charges and leaks, with multi-server fault injection, accounting invariants, and permission tests across endpoints, hubs and AI tools.

This is authorized testing of the maintainer's own code, on test sites only. It never touches a live site, a live payment account or real personal data. This plan is public, so it describes what is built and tested and never a result, and the order of the work says nothing about the state of any area: [section 5.10](#510-how-findings-are-handled) says where results go.

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

**What it is**

- A simulation kit: seeded random choices, a virtual clock, a scheduler, fault points, shrinking, and a failure file that replays one failure.
- A test cluster: two or more Orchard Core servers on one PostgreSQL or SQL Server database and one Redis, inside one process or as separate processes that can really be killed.
- Stateful fakes of the payment provider and of the bank, checked against the real provider's test mode and against published file examples.
- A money oracle: rules written from the documentation alone, by someone who did not build the scenarios, that decide from the outside whether money, stock, balances and numbers add up.
- An access matrix: one reviewed list of who may call each HTTP endpoint, hub method and AI tool, read from the running site, with tests that call each one as many different callers.
- A short run on every pull request, a long run every night, and a score that says how many planted defects the suites catch.

**What it is not**

- Not a penetration test by a person, and not a replacement for one. PR #1558 has a runbook for that (`docs/engineering/psa/security/penetration-test-runbook.md`).
- Not a new payment feature, limit or permission. Fixes the suites lead to are separate pull requests in the module that owns the code.
- Not denial-of-service testing. The rush measures correctness and refusals under contention, not how to bring a site down.
- Not rate limits, outbound network rules or code-quality ratchets. Those have their own work (PR #1319).
- Not calls and texts (project 07), payroll tax figures (01), or ledger postings (10). Payroll is in scope from the finished pay statement to the bank file.
- No release step.

## 2. What exists today

Paths were opened at 159a3d2b. The table says what exists and who owns it, not how well it does. Counts come from a script over the tracked files of `src/` that strips comments. They size the work; the running site decides what exists (item 09-P6-1).

**Money code**

| Area | What belongs to it | Where |
| --- | --- | --- |
| Payment contracts | `Money`, balance ledgers, payment, refund and return events | [Payments.Abstractions](../../../src/Abstractions/CrestApps.OrchardCore.Payments.Abstractions) |
| Checkout engine | Checkout states, payment attempts, completion, cancel and expiry | [DefaultCheckoutEngine.cs](../../../src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutEngine.cs) |
| Reconciliation | Scheduled work on open checkouts | [CheckoutReconciliationBackgroundTask.cs](../../../src/Modules/CrestApps.OrchardCore.Checkout/Tasks/CheckoutReconciliationBackgroundTask.cs) |
| Refunds | Refund requests and their records | [DefaultCheckoutRefundService.cs](../../../src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutRefundService.cs) |
| Balances that pay | Gift cards, store credit, loyalty points, account terms, booking balances and till cash, through one ledger | [CheckoutTenderLedger.cs](../../../src/Core/CrestApps.OrchardCore.Checkout.Core/Services/CheckoutTenderLedger.cs), [GiftCardTenderProvider.cs](../../../src/Core/CrestApps.OrchardCore.Orders.Core/Services/GiftCardTenderProvider.cs) |
| Debts and settlement | Transactions, their payments, credits, reminders and settlement | [Transactions.Core](../../../src/Core/CrestApps.OrchardCore.Transactions.Core/Services) |
| Stripe | Payment intents, subscriptions, refunds, saved methods, terminals, transfers and one signed webhook | [Startup.cs](../../../src/Modules/CrestApps.OrchardCore.Stripe/Startup.cs), [CreateWebhookEndpoint.cs](../../../src/Modules/CrestApps.OrchardCore.Stripe/Endpoints/CreateWebhookEndpoint.cs) |
| Webhook inbox | Stores and processes provider notices; 8 handlers | [ProviderWebhookInbox.cs](../../../src/Core/CrestApps.OrchardCore.Webhooks.Core/Services/ProviderWebhookInbox.cs) |
| Stock | Holds, sales, returns, counts and transfers | [DefaultInventoryService.cs](../../../src/Core/CrestApps.OrchardCore.Inventory.Core/Services/DefaultInventoryService.cs) |
| Numbers | Number series for invoices, orders, receipts and credit notes | [DocumentNumberSequence.cs](../../../src/Core/CrestApps.OrchardCore.YesSql.Core/Numbering/DocumentNumberSequence.cs), [SequentialFinancialDocumentNumberGenerator.cs](../../../src/Core/CrestApps.OrchardCore.Transactions.Core/Services/SequentialFinancialDocumentNumberGenerator.cs) |
| Work queues and locks | Leased work and named locks that other modules use | [LeasedWorkRunner.cs](../../../src/Core/CrestApps.OrchardCore.YesSql.Core/WorkQueues/LeasedWorkRunner.cs), [DistributedLockExtensions.cs](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/Locking/DistributedLockExtensions.cs) |
| Payroll and bank files | Pay statements, disbursements, bank files, returns, corrections and customer debits | [PayStatementPaymentMethods.cs](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayStatementPaymentMethods.cs), [DisbursementService.cs](../../../src/Core/CrestApps.OrchardCore.Banking.Core/Disbursements/Services/DisbursementService.cs), [AchFileService.cs](../../../src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchFileService.cs), [AchReturnService.cs](../../../src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchReturnService.cs) |
| Other modules that move money | Installments and renewals, bookings, donations, vendor payouts, registers, signed payment authorizations, transfers through Plaid | [Subscriptions.Core](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services), [Bookings](../../../src/Modules/CrestApps.OrchardCore.Bookings/Services), [Fundraising](../../../src/Modules/CrestApps.OrchardCore.Fundraising/Services), [Marketplace](../../../src/Modules/CrestApps.OrchardCore.Marketplace/Services), [PointOfSale](../../../src/Modules/CrestApps.OrchardCore.PointOfSale/Services), [PaymentAuthorizations.Core](../../../src/Core/CrestApps.OrchardCore.PaymentAuthorizations.Core), [Plaid.Core](../../../src/Core/CrestApps.OrchardCore.Plaid.Core/Services) |
| Time | `src/` reads the time through `IClock` or `TimeProvider`: the script finds no `DateTime.UtcNow` or `DateTimeOffset.UtcNow` in code, so a test can own the clock | whole of `src/` |

**Ways in**

| Surface | Count at 159a3d2b | How access is declared |
| --- | --- | --- |
| Controllers and actions in `src/Modules` | 410 controllers, about 2,250 actions; 126 and about 680 of them in the 31 money modules listed below | `[Admin]`, `[Authorize]`, a permission check in the action, the shared base [CatalogAdminController.cs](../../../src/Core/CrestApps.OrchardCore.Core/Controllers/CatalogAdminController.cs), an access service of the module, or a token in the link |
| Minimal API mappings in `src/Modules` | 366, 135 of them in the money modules | Route groups ([ModuleApi.cs](../../../src/Core/CrestApps.OrchardCore.Core/Api/ModuleApi.cs), [CommerceApi.cs](../../../src/Core/CrestApps.OrchardCore.Commerce.Api.Core/CommerceApi.cs)), `AllowAnonymous`, guest tokens, a check in the handler, or a provider signature |
| SignalR hubs in modules | 8 (Telephony, Contact Center, Messaging, Dispatch, Tickets, Reports, AI chat, AI chat interactions) | `[Authorize]` and checks in the methods. Some methods come from the CrestApps.Core package |
| AI tools | 885 in the generated list | One reviewed access rule per tool ([tool-access-rules.md](../ai/tool-access-rules.md)) |
| MCP, A2A and storefront WebMCP | [AI.Mcp](../../../src/Modules/CrestApps.OrchardCore.AI.Mcp), [AI.A2A](../../../src/Modules/CrestApps.OrchardCore.AI.A2A), [AI.WebMcp](../../../src/Modules/CrestApps.OrchardCore.AI.WebMcp) | The same tool rules, plus an API key or OpenID sign-in |
| Permissions | 580 permission fields, 148 permission providers | [CheckoutPermissionsProvider.cs](../../../src/Modules/CrestApps.OrchardCore.Checkout/Services/CheckoutPermissionsProvider.cs) is a typical one |
| Background tasks | 150 | Not callable from outside; PR #1706 turns most of them into jobs that an administrator can start |
| GraphQL | No type or query of our own found | Orchard Core's own endpoint is upstream |

"Money modules" in this plan are Accounts.B2B, AgenticCommerce, Agreements.Invoicing, Banking, Bookings, Carts, Checkout, Checkout.BankDebits, Classifieds, Commerce, Commerce.Webhooks, Customers, Downloads, Fundraising, Inventory, Invoicing, Marketplace, Memberships, Orders, PayLater, PaymentAuthorizations, Payroll, Plaid, PointOfSale, Products, Receipts, Shipping, Stripe, Subscriptions, Transactions and Webhooks.

**Tests**

| What | Where |
| --- | --- |
| One real Orchard Core host per suite, on SQLite or SQL Server, with its own data folder | [OrchardTestHost.cs](../../../tests/CrestApps.OrchardCore.Testing/OrchardTestHost.cs), [TestDatabase.cs](../../../tests/CrestApps.OrchardCore.Testing/TestDatabase.cs) |
| Site-level commerce suites | [Commerce.IntegrationTests](../../../tests/CrestApps.OrchardCore.Commerce.IntegrationTests) |
| Site-level payment authorization suites, with some hand-written faulty services | [PaymentAuthorizations.IntegrationTests](../../../tests/CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests) |
| Site-level banking and payroll deposit suites | [Banking.IntegrationTests](../../../tests/CrestApps.OrchardCore.Banking.IntegrationTests) |
| Two-node Redis backplane tests, two-session state tests, and PostgreSQL migration and query plan gates | [ContactCenter.DistributedTests](../../../tests/CrestApps.OrchardCore.ContactCenter.DistributedTests) |
| Seeded property tests of the call state machine: random lifecycles, delivered again, twice and out of order | [CallStateMachinePropertyTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/CallStateMachinePropertyTests.cs), [CallStateMachineSequenceGenerator.cs](../../../tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/StateMachine/CallStateMachineSequenceGenerator.cs) |
| A test payment provider inside the product, driven by magic amounts | [TestCheckoutPaymentProvider.cs](../../../src/Modules/CrestApps.OrchardCore.Checkout/Services/TestCheckoutPaymentProvider.cs) |
| Architecture guards for payment providers | [ProviderWriteIdempotencyArchitectureTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Architecture/ProviderWriteIdempotencyArchitectureTests.cs), [ProviderHttpRetryArchitectureTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Architecture/ProviderHttpRetryArchitectureTests.cs), [PaymentProviderCapabilityTruthfulnessTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Architecture/PaymentProviderCapabilityTruthfulnessTests.cs) |
| Every AI tool has a rule, the list equals the code, every policy can be created on a real tenant | [AIToolAccessRuleListTests.cs](../../../tests/CrestApps.OrchardCore.Tests/AI/Access/AIToolAccessRuleListTests.cs), [AIToolAccessRuleActivationTests.cs](../../../tests/CrestApps.OrchardCore.ContactCenter.FeatureActivationTests/AIToolAccessRuleActivationTests.cs) |
| Two tenants in one host | [TenantIsolationTests.cs](../../../tests/CrestApps.OrchardCore.ContactCenter.FeatureActivationTests/TenantIsolation/TenantIsolationTests.cs), [TenantHierarchy.IntegrationTests](../../../tests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests) |

**Built in open pull requests, so not planned again here**

| Pull request | Built there | What this project does with it |
| --- | --- | --- |
| #1319 | `IAttemptLimiter` and rate-limit groups on endpoints, with `EndpointRateLimitGroupTests` and `CommerceEndpointsFixture`, which read the endpoints of a running tenant with the money features on; architecture ratchets; more unit, SQLite and concurrency tests in the modules it changes | Reuses the way it reads endpoints (09-P6-1). Its tests stay where they are; a scenario here is added only for what a test inside one service can't show: several steps, several servers, the outside world. The rush sends distinct buyer addresses, so it measures contention and not the limiter |
| #1558 | PSA modules; `Architecture/Isolation` probes that no user sees another account's records in PSA lists and data sets; `Psa.IntegrationTests`; threat models and a verification checklist per PSA area | The matrix picks up its endpoints when it merges. Its probes stay; ours are HTTP-level |
| #1706 | Background work as jobs | The cluster's driver runs `IBackgroundTask` now and jobs once it is merged (09-P2-7) |
| #1711 | Canadian EFT files beside ACH | The fake bank gets an EFT mode after it merges (listed in 09-P3-6 as a follow-up) |

Every P5 and P6 item starts by checking which open pull requests change the module it covers, and waits for those that do.

## 3. Gaps

These are missing test tools and missing lists. None of them is a statement about how a module behaves.

- **G1. No shared test cluster.** [OrchardTestHost.cs](../../../tests/CrestApps.OrchardCore.Testing/OrchardTestHost.cs) starts one server with a folder of its own; the two-node suite has minimal hosts of its own.
- **G2. No shared way to cause a failure.** Suites that need one write a faulty service by hand. There is no common way to say "stop the server here" or "lose this answer", and none that visits every step of an operation.
- **G3. No reusable simulation kit.** The call state machine tests generate seeded sequences and print the seed, but the generator is theirs alone, and nothing shrinks a failure, schedules several actors or replays a file. The test projects reference no property-testing library ([Directory.Packages.props](../../../Directory.Packages.props)).
- **G4. No fake payment provider or bank with a memory of its own,** so there is no second side to compare a site with.
- **G5. No single written list of what must add up.** The rules are spread over the documentation pages.
- **G6. No load suite for a burst of buyers,** and so no figure for how many are turned away and why.
- **G7. AI tools have one reviewed list of who may call them; HTTP endpoints and hub methods have their declarations in the code** and tests per module, but no such list.
- **G8. No common helper that pairs a refusal with proof that the same request works for someone allowed.** Without the pair a 404 or a validation error looks like a refusal.
- **G9. No score for the tests themselves.** Nothing measures what share of realistic mistakes the suites catch.
- **G10. No written procedure for findings made by an automated run in a public repository.** [SECURITY.md](../../../SECURITY.md) says how to report; it doesn't cover CI logs, artifacts, branches and regression tests.

## 4. Definition of complete

| # | Criterion | Checked by |
| --- | --- | --- |
| A1 | The same seed gives a byte-identical trace in 1,000 runs of the kit's own samples, on Linux and Windows | `Testing.Simulation` self-tests, every pull request |
| A2 | Of 100 failures from planted defects on the in-process cluster, at least 95 replay at the first try from their failure file, and the median shrunk scenario has at most 10 operations | Effectiveness run (09-P7-3) |
| A3 | Every contract scenario gives the same answers, objects, search results and events on the fake provider and on Stripe's test mode, for every field that our code reads. Other differences are listed | Contract suite against test mode, run by whoever holds the key, at each Stripe.net or API version change and at least quarterly |
| A4 | Systematic sweep: for every money operation in [5.6](#56-scenarios), each fault kind at each fault point the operation reaches, one at a time, breaks no rule of the oracle | Nightly; the fixed subset on every pull request |
| A5 | 1,000,000 random operations on PostgreSQL and 100,000 on SQL Server, with 0 to 5 faults per scenario, break no rule. Counted over consecutive nightly runs on one commit range | Nightly totals (private) |
| A6 | Rush: 2,000 buyers of one unit each, 500 units, 3 servers: never more than 500 units sold, and exactly 500 when every buyer who gets a hold pays and the others try again until told that it's sold out; 0 double charges, 0 holds left after the hold time, every refusal has a reason. The share of buyers refused while units remained, orders per second and the slowest 5% are recorded; the limit for refusals is set from the first measurement (question Q3) | Rush suite on the private runner, on a named machine for the figures |
| A7 | Every endpoint, hub method, AI tool, MCP resource and A2A skill the running sites expose has an entry in the matrix or the tool list, for every CrestApps feature that can be enabled in a test. Features that can't (they need hardware or an outside account) are reported to the maintainer | `AccessSurfaceCoverageTests`, every pull request |
| A8 | Anonymous callers, signed-in callers without permissions, and callers with every permission except the needed ones are refused on 100% of the entries that need one, and a refused call writes nothing except allowed audit and counter records | Access suites |
| A9 | Refusals are proven by a matching allowed call: 100% of entries in the money modules; at least 90% elsewhere. The list of the rest stays with the maintainer; the public run prints only the count | Same |
| A10 | For every owned object kind in [5.8](#58-access-matrix-and-probes), another customer, a guest with another token and a user of another tenant can't read, change or learn of it, and no response to them holds a marked value they may not see | Ownership and leak suites |
| A11 | Each AI tool gives the same decision in chat, over MCP and over any other way it is offered | Tool door tests |
| A12 | A new endpoint, hub method or tool without an entry fails the pull request, and so does an entry whose surface is gone | Proven by a test project that adds one of each |
| A13 | Sealed planted defects (S4): the nightly suites find at least 90% of at least 60 money and access defects and every one marked critical; the pull request suites find at least 60%. Fewer than 1 false alarm per 1,000 scenarios on unchanged code | S4 runner; the builders see only the score |
| A14 | The pull request suites take at most 15 minutes in their own job, so they never set the length of PR - CI | CI timing, measured over 20 runs |
| A15 | Every finding went through 5.10, and its regression test landed with or after its fix | Private log kept by the maintainer |

## 5. Design and where the code goes

### 5.1 Projects

Everything is test code. No product module gets a test hook, a fake or a fault point.

| New project under `tests/` | Holds | May reference |
| --- | --- | --- |
| `CrestApps.OrchardCore.Testing.Simulation` | S2 core: random source, clock, event queue, scheduler, fault plan, scenario, shrinker, failure file | Nothing of ours, no Orchard Core, no ASP.NET Core |
| `CrestApps.OrchardCore.Testing.Cluster` | S2 for sites: servers on one database, simulated cache, fault adapters, process servers, background work driver | `Testing`, `Testing.Simulation` |
| `CrestApps.OrchardCore.Testing.Node` | A small executable site that a test starts as a separate process and can kill | `Testing.Cluster` and the modules under test |
| `CrestApps.OrchardCore.Testing.Payments` | Fake Stripe, fake bank, fake transfers | `Testing.Simulation`, ASP.NET Core; not our Stripe or ACH code |
| `CrestApps.OrchardCore.Testing.MoneyOracle` | Facts and rules | Nothing of ours; an architecture test enforces it |
| `CrestApps.OrchardCore.Money.SimulationTests` | Scenarios, fact readers, sweeps, rush | All of the above |
| `CrestApps.OrchardCore.Access.Tests` | Access matrix, surface reader, callers, probes | `Testing`, `Testing.Cluster` |

Reuse ladder: step 1 for `OrchardTestHost`, `TestForm` and the tool access list; step 3 for `OrchardTestHost`, which gets the missing options (shared data folder, PostgreSQL through S1); step 4 for the kit, because projects 07, 09 and 12 need it. The existing `CrestApps.OrchardCore.Testing` gets the two small adapters between the kit and Orchard Core (`SimulationClock : IClock` and `SimulatedDistributedLock : IDistributedLock`), so a project can run real services in virtual time without the cluster. `AGENTS.md` says never to write another test host, so each server of a cluster *is* an `OrchardTestHost`.

### 5.2 Simulation kit (S2)

The core knows nothing about sites, so project 12 can simulate a staffing day with it and project 07 can simulate carriers and agents.

| Type | What it gives |
| --- | --- |
| `SimulationSeed` | A printable seed with the kit's version, such as `v1:9f3c…`. A new kit version never reuses an old seed silently |
| `SimulationRandom` | Our own small generator (a published 64-bit algorithm, with its reference test vectors), split into named streams. Drawing one more number for "prices" doesn't change "faults" |
| `VirtualClock : TimeProvider` | Time and its timers move only when the scheduler moves them. `SimulationClock` in `CrestApps.OrchardCore.Testing` shows it as Orchard Core's `IClock`, with an offset per server for clock skew |
| `SimulationQueue` | Future events by time, then by order of entry: arrivals, timeouts, notices, sweeps. The discrete-event half that 07 and 12 mostly need |
| `SimulationScheduler` | Runs several actors, one at a time between yield points, in an order the seed decides |
| `FaultPoint`, `Fault` and `FaultPlan` | Where a run may fail and what happens there. The kind of a fault is a name, and each project registers the kinds of its own boundaries (a carrier's lost hang-up is not a database's lost commit). A plan is data: it can be listed, enumerated, shrunk and stored |
| `Scenario<TOperation>` | Seed, operations, fault plan and schedule. Operations are records, so a scenario is a file. It is the ready-made shape; a project may bring its own scenario type (a world of agents and contacts, a routing state) |
| `ScenarioRunner<TScenario>` | Runs a scenario against a target and returns the trace and the broken rules |
| `ScenarioShrinker<TScenario>` | Asks an `IScenarioSimplifier<TScenario>` for simpler candidates and keeps those that still break the same rule. The one for `Scenario<TOperation>` removes operations, then faults, then schedule switches, then makes values simpler. It stops after a set number of runs, 200 by default |
| `FailureFile` | JSON with the kit version, scenario type and its version, commit, seed, shrunk scenario, original scenario, rule id, trace and free environment values such as the database. `CRESTAPPS_SIMULATION_REPLAY=<file>` replays it in the same test project |

```csharp
public sealed record FaultPoint(string Boundary, string Name, int Hit);
public sealed record Fault(string Kind, IReadOnlyDictionary<string, string> Arguments);
public Task<ScenarioResult> RunAsync(TScenario scenario, CancellationToken cancellationToken);
public interface IScenarioSimplifier<TScenario> { IEnumerable<TScenario> Simplify(TScenario scenario); }
```

What each consumer takes:

| Consumer | Takes | Brings |
| --- | --- | --- |
| Project 07 | P1 and the two Orchard adapters. P2 only for its two-node and whole-site lanes | Its world as the scenario type, a simplifier that removes agents, contacts and calls, carrier faults, its invariants |
| Project 12 | P1: seeds, clock, queue, shrinking of a routing state | Its state generator and simplifier. The staffing simulator that ships in the product has its own event queue, because a product can't reference a test library |
| Others (04, 05, 06, 08, 10, 11) | The clock, the random source, fault points or the shrinker, when the kit is there | Their scenarios |

How several actors stay repeatable: an actor (a buyer's request, a notice, a sweep on server 2) runs until it reaches a yield point, which is any call that crosses a boundary in 5.4. The scheduler then picks who goes next. An actor that waits on a database row another actor holds never reaches its next yield point, so after a short real wait the scheduler marks it blocked and lets another run. The trace records that choice, and a replay follows the trace instead of choosing again.

**Decisions**

| Decision | Why | Rejected |
| --- | --- | --- |
| A kit of our own for scenarios | The scenario must be data we can store, enumerate and shrink over minutes-long site runs, with virtual time and faults. | A property-testing library as the base: they shrink by generating again, many times, which suits functions. [CsCheck](https://www.nuget.org/packages/CsCheck) (Apache-2.0) may be used for pure calculators |
| Control at the boundaries (database, lock, cache, HTTP, clock) | Works on unchanged product assemblies and visits every place where two servers can disagree | Rewriting assemblies to control every task switch: it would have to cover Orchard Core, YesSql and the drivers |
| Named random streams and our own generator | Old seeds keep their meaning when a scenario grows or .NET changes | `new Random(seed)` |
| Failure files keep both the shrunk and the original scenario | Shrinking can move to another defect; the rule id must match and the original stays | Shrunk only |

### 5.3 Test cluster

- **Servers.** `TestCluster.StartAsync(servers: 2, …)` starts `OrchardTestHost`s that share one database, one `App_Data` folder (tenant settings, data protection keys, private files) and one Redis or simulated lock. Orchard Core's document concurrency check has its production setting.
- **Features of a multi-server site.** The real-Redis mode turns on what the documentation tells an operator to: `OrchardCore.Redis`, `OrchardCore.Redis.Lock`, `OrchardCore.Redis.Cache` and `OrchardCore.Redis.Bus` ([commerce-operations.md](../../../src/CrestApps.Docs/docs/modules/commerce-operations.md)).

| Mode | Servers | Lock and cache | Time | Repeatable | Used for |
| --- | --- | --- | --- | --- | --- |
| **Stepped** | In one process | Simulated, expiring by the virtual clock | Virtual | Yes | Sweeps, random scenarios, shrinking |
| **Live** | In separate processes | Redis | Real | No; the history is kept and checked | Real kills, real expiry, contention, the rush. Private runner only |

- **Why both.** Servers in one process share static fields, so the stepped mode can hide a mistake that only separate processes show. The live mode finds those; its failures are then written as stepped scenarios where possible.
- **Simulated lock and cache.** They implement `IDistributedLock` and `IDistributedCache` with expiry on the virtual clock. One contract suite runs against them and against Orchard Core's Redis versions, so the simulation can't promise more than Redis gives.
- **Database.** PostgreSQL first and SQL Server for the nightly leg, both through S1. SQLite allows one writer at a time, so it is used only for the kit's own quick tests.
- **Fresh state.** One tenant is set up per feature set, then kept as a database template (PostgreSQL) or backup (SQL Server) with a copy of its folder. A replay always starts from it. Random scenarios share a site for a batch of 50 with new customers, products and orders each, and the oracle runs over everything after each scenario.
- **Background work.** `BackgroundWorkDriver` runs what is due by the virtual clock, on a server the scheduler picks. It reads `IBackgroundTask` registrations today and Orchard Core jobs after PR #1706.

### 5.4 Fault points

| Boundary | How it is reached without changing the product | Faults |
| --- | --- | --- |
| Database | YesSql's connection factory is set on the tenant's store; the wrapper sees each command, begin, commit and rollback | Stop before or after commit, lost commit answer, deadlock, serialization failure, version conflict, timeout, connection lost |
| Lock | Decorated `IDistributedLock` | Not acquired, expires while held, release lost, service gone |
| Cache | Decorated `IDistributedCache` | Entry gone, service gone |
| Provider calls | A handler on the named HTTP clients, pointing at the fake. Clients made outside the factory go through the process-wide `HttpClient.DefaultProxy`, which refuses every address that isn't this machine and names it | Refused before processing, processed but answer lost, slow, 409, 429, 500, repeated by the client library |
| Provider notices | The fake sends real signed requests to the site's own webhook address | Lost, late by minutes or days, twice at once on two servers, in the wrong order, after the checkout ended |
| Clock | Offset per server, jumps, daylight saving changes in the site's time zone | Skew up to 5 minutes, sweeps that run late or twice |
| Server | Stepped: all of a server's connections die at once and its locks stay until they expire. Live: the process is killed | Stop at any of the points above, restart, second server takes over |
| Redis and database, live | A small TCP relay in the test process | Cut, delay, reconnect |
| E-mail, text messages, files | Recorders and a failing file store | Failure after the money moved |

Two kinds of run use them. Every area gets every fault kind at every step; the lists in 5.6 and P5 name operations only. The **sweep** runs an operation once, records every fault point it reaches, then runs it again for each point and fault kind. It is complete for single faults. The **random runs** mix operations, actors and up to five faults.

### 5.5 Fakes

**Fake Stripe** is a small ASP.NET Core server with its own ledger. It speaks the part of the API that our code calls (found by script: payment intents and their search, payment methods, customers, refunds, subscriptions and schedules, invoices, prices, products, coupons, setup or checkout sessions, transfers, accounts, account links, terminal readers and locations). The calls of the store's own set-up pages (webhook endpoint, domains, connecting an account) aren't part of it: tests write those settings directly.

- Idempotency keys as Stripe documents them for API v1: once an endpoint has started, its first status and body are stored and given again, a 500 included; nothing is stored for a request that failed validation or met another one with the same key in flight; other parameters with a known key are refused; a key may be gone once it is 24 hours old on the virtual clock (the seed decides when the fake drops it).
- Search results that arrive late, as documented, while reading by id is exact.
- Payment intents with their states, client-side confirmation, 3-D Secure outcomes, declines by test card, partial and cancelled captures, processing states.
- Refunds that succeed, wait, fail later, and refunds made at the provider without the site.
- Disputes opened, updated, won and lost.
- Subscriptions that bill, fail, retry and end on the virtual clock.
- Notices signed the way Stripe signs them, with event ids, repeats and no promised order, in the API version that our Stripe.net package is pinned to.
- Its own faults: refuse before processing, process and lose the answer, answer late, answer 409, 429 or 500, each with the `Stripe-Should-Retry` header as Stripe would send it, because Stripe.net decides by it whether to try again.
- Amounts follow Stripe's currency rules, which differ from ISO 4217 for a few currencies and for three-decimal amounts.
- Stripe.net checks a notice's age against the computer's clock, not the site's `IClock`. The fake signs every notice with the real time; only the event's own times and its arrival follow the virtual clock.
- Shared payment tokens are sent as raw requests with a preview API version ([StripePaymentIntentService.cs](../../../src/Modules/CrestApps.OrchardCore.Stripe/Services/StripePaymentIntentService.cs)), and parts of the answers are read as JSON. The fake, the field list below and the contract suite cover them by hand.
- `Customer` actions for the scenarios, standing in for Stripe's browser script: enter a card, confirm, close the tab, come back later, use two tabs. The script itself isn't tested here.

A fake can be wrong in what it leaves out, so it follows two rules: an unknown path, parameter or combination is an error, never ignored; and a field is filled only where Stripe fills it. Its **calibration** is a contract suite: the same list of scenarios runs against the fake and against Stripe's test mode with Stripe.net, and compares states, amounts, error codes, search results, events and every field that our code reads. The list of those fields is made by script from our use of Stripe.net's types. Events are read from Stripe's event list, so the suite needs no public address; billing over time uses Stripe's test clocks. Test-mode answers are recorded, cleaned of account details and committed, so the suite also runs without a key. [stripe-mock](https://github.com/stripe/stripe-mock) is not enough: its own description says that it keeps no state.

**Fake bank** reads the files the site makes with a reader written from the format rules and not from `Ach.Core`, moves money between fake accounts by the banking calendar, and writes return, correction and late-return files. Its reader and writer are checked against the golden files the unit tests already hold ([Ach tests](../../../tests/CrestApps.OrchardCore.Tests/Ach)) and against published examples. Fake transfers cover the Plaid path; the same recorder can compare them with Plaid's sandbox when the maintainer has a key.

### 5.6 Scenarios

Each area has a small model (what a correct shop would hold), a set of operations with weights, and all fault points above. Every operation runs alone, twice at once, and mixed with the others, on one server and on two.

| Area | Operations |
| --- | --- |
| One-time checkout | Start, edit, apply and remove codes and balances, begin, pay, authenticate, decline, switch method, cancel, expire, come back |
| Currencies | Every operation in currencies with 0, 2 and 3 decimals; tax included and excluded |
| Refunds and disputes | Full and partial refund, refund at the provider, dispute, return of goods |
| Balances | Gift card issue, spend, refund back, adjust; store credit; loyalty; account terms and their credit limit; coupons and their limits |
| Stock | Hold, renew, expire, sell, restock, transfer, count, backorder, purchase order receipt |
| Subscriptions and installments | Start, renew, fail, recover, pause, change plan, cancel, end |
| Debts | Pay links, invoice payments, partial payments, credits, automatic charges, bookings with a deposit and a balance |
| Sales with side effects | Donations, memberships, downloads, course seats, tenant plans: granted once when paid, taken back when the documentation says so |
| Registers | Shift, cash, card, split payment, return, close |
| Payouts | Vendor earnings, holds, payout, refund |
| Payroll and bank | Pay run to disbursements to a file, returns and corrections, a new attempt, checks, customer debits, small deposits |
| Other doors | The commerce API with `Idempotency-Key`, agent checkout, AI tools that charge or refund |
| Plumbing | Number series, the webhook inbox, leased queues |

### 5.7 Money oracle

The oracle gets **facts** and returns broken **rules**. Facts come from both sides: what the fakes say happened outside (charges, refunds, transfers, bank postings) and what the site says through its records. A rule never calls product code. Each rule names the documentation sentence it comes from; where the documentation is unclear, the author asks the maintainer and the answer goes into the documentation first. Each rule also states what it promises under each fault kind of 5.4: a promise that rests on something a fault takes away, such as a cached answer or a held lock, is stated for that case in writing, not skipped.

| Rule | Must hold | Source |
| --- | --- | --- |
| R1 | One debt is charged at most once: per obligation, at most one successful charge outside | [checkout.md](../../../src/CrestApps.Docs/docs/modules/checkout.md) |
| R2 | Money taken = money applied to orders, debts and subscriptions + money given back + money listed as an open payment issue | same |
| R3 | Money given back for a payment never exceeds what it took, and both sides list the same refunds | same |
| R4 | A completed checkout was paid what its final invoice asked, in its currency | same |
| R5 | Balance = issued + added + given back − spent; never below zero; holds never exceed it | same, [carts-and-orders.md](../../../src/CrestApps.Docs/docs/modules/carts-and-orders.md), [customers.md](../../../src/CrestApps.Docs/docs/modules/customers.md) |
| R6 | A code is used no more often than its limits allow | [commerce-completion-plan.md](../commerce/commerce-completion-plan.md), decision CC-D3 |
| R7 | Units on hand = the sum of movements; units reserved = the sum of live holds; units sold beyond stock only on backorder or reported as a shortage | [inventory.md](../../../src/CrestApps.Docs/docs/modules/inventory.md) |
| R8 | No number is given twice. Invoice, credit note and order series have no gaps; receipt series may, as documented | [commerce.md](../../../src/CrestApps.Docs/docs/modules/commerce.md), [transactions.md](../../../src/CrestApps.Docs/docs/modules/transactions.md) |
| R9 | A billing cycle is charged and recorded once; an installment schedule adds up to its total | [subscriptions.md](../../../src/CrestApps.Docs/docs/modules/subscriptions.md), [installment-plans.md](../../../src/CrestApps.Docs/docs/modules/installment-plans.md) |
| R10 | Vendor earnings = sale after discounts − commission − refunds; payouts never exceed them; each payout moves once | [marketplace.md](../../../src/CrestApps.Docs/docs/modules/marketplace.md) |
| R11 | Drawer = float + cash kept ± cash movements | [point-of-sale.md](../../../src/CrestApps.Docs/docs/modules/point-of-sale.md) |
| R12 | A pay statement's net = its payments that were not returned, failed or cancelled, once each payment is settled; nobody's net leaves twice | [payroll.md](../../../src/CrestApps.Docs/docs/modules/payroll.md), [banking.md](../../../src/CrestApps.Docs/docs/modules/banking.md) |
| R13 | A payment is in at most one bank file that was not rejected; file totals equal their entries; a return is applied once | [ach-origination.md](../../../src/CrestApps.Docs/docs/modules/ach-origination.md) |
| R14 | A customer debit is presented again only within the documented limit, and never after a return that forbids it | [bank-debits.md](../../../src/CrestApps.Docs/docs/modules/bank-debits.md) |
| R15 | Charges under a signed authorization stay within its amount, count, dates and sources | [payment-authorizations.md](../../../src/CrestApps.Docs/docs/modules/payment-authorizations.md) |
| R16 | What a purchase grants is granted once, and not for a payment that never settled, except where the documentation allows it | module pages |
| R17 | A donation campaign's total = donations − refunds | [fundraising.md](../../../src/CrestApps.Docs/docs/modules/fundraising.md) |
| R18 | The same `Idempotency-Key` and request gives the same answer and one effect | [commerce-api.md](../../../src/CrestApps.Docs/docs/modules/commerce-api.md) |
| R19 | **Everything ends.** After the last fault, within a stated virtual time, every payment, refund, payout, transfer, hold and queue item is final or in front of a person as an issue | per record, stated by the oracle's author |
| R20 | Nothing of one tenant appears in another | [commerce-operations.md](../../../src/CrestApps.Docs/docs/modules/commerce-operations.md) |

R19 stands beside R1 because an oracle without it would accept a shop that never finishes anything. When project 10's ledger exists, its feed becomes one more side to compare (S6); this project adds no posting path.

### 5.8 Access matrix and probes

**Reading the surface.** `AccessSurface` asks the running tenant: endpoints from its endpoint data source (controllers, minimal APIs, hub routes and their metadata), hub methods from the hub types those routes name, AI tools from the registered tool definitions, MCP tools, prompts and resources by listing them over MCP, A2A skills from the agent card. Names are never searched in source files. Each surface gets a stable key, such as `Orders | POST | api/commerce/v1/me/orders/{orderId}/returns`.

**Declaring who may call it.**

| Decision | Why | Rejected |
| --- | --- | --- |
| One reviewed file per module, `tests/CrestApps.OrchardCore.Access.Tests/Matrix/{Module}.access.json` | No product change for about 2,600 surfaces, a change shows as a line in the review, and it follows the public API baselines and the tool access list, which work this way today | An attribute on every action: near the code, but 400 controllers change at once and the same person writes both. It can come later for new modules (Q5) |
| AI tools keep their own rule and [their list](../ai/tool-access-rules.md); the matrix only points to it | One owner per concept | A second list of 885 tools |
| The expected value is written from the documentation, the permission's description and the menu, by someone who doesn't look at the action's code, and then compared | A list generated from behavior would approve whatever the code does | Generate and accept |

An entry says: `access` (`Public`, `SignedIn`, `Permission`, `AnyOf`, `AllOf`, `Owner`, `LinkToken`, `ProviderSignature`, `ApiKey`), the permissions, the object kind it touches, whether a caller who may not see the object gets 403 or 404, and for `Public` a reason.

**Callers.** Anonymous; signed in without permissions; exactly the needed permission; every permission except the needed ones and those that imply them; each role a feature ships; the owner; another customer; another member and a former member of the same account; a guest with the right token, another token and an expired one; an API client with only an application identity; a disabled, a locked-out and a just-demoted user with a live session; a delegated user of a parent tenant; the same user on another tenant.

**Probe rules**

- A refusal counts only when the same request, with the same object, succeeds for an allowed caller (A9). Requests come from the page's own form ([TestForm.cs](../../../tests/CrestApps.OrchardCore.Testing/TestForm.cs)), the API's description, or a written example.
- A refused request must not write. The database wrapper of 5.4 records statements per request.
- Marked values: every private field of every seeded object (names, addresses, tax ids, bank numbers, pay, codes, notes, tokens) holds a unique marker that names its owner. Every response, export, PDF text, hub message, tool result, outgoing webhook, e-mail and log line is searched for markers its receiver may not see.
- Objects: orders, returns, invoices, transactions, receipts, checkouts, carts, saved payment methods, gift cards, store credit, addresses, subscriptions, installment plans, bookings, downloads, donations, vendor accounts, pay statements, bank accounts, disbursements, tickets, chats, voicemails, reports and exports.
- Whole lists too: search boxes, filters, sorting, counts, autocomplete and paging must not reveal what the page hides.

**The rule for new code.** A test compares the surface with the matrix in both directions. A new endpoint without an entry fails the build with the text to add and a link to the guide.

### 5.9 Runs

Measured on Main - CI run 51703063316 (25 December 2026): unit tests on Linux 11 minutes, feature activation 8, integration 28, browser 25, Contact Center distributed 2. A new Linux job of up to 15 minutes therefore doesn't lengthen a run.

| Run | When | Content | Where results go |
| --- | --- | --- | --- |
| Pull request | Every push | Kit self-tests, oracle tests, the fixed sweep subset, a fixed list of seeds, surface coverage, access probes for the money modules and for modules the change touches | Public CI |
| Merge queue | Full - CI long suites | All access probes, the larger sweep and more fixed seeds in stepped mode on PostgreSQL | Public CI |
| Nightly | Once a day on `main` | New random seeds, the full sweep, SQL Server, live mode with kills, the rush, all callers | **Private** (S4) |
| On demand | Before a large merge | Any of the above on a branch | Private |

Public CI runs only repeatable scenarios that already pass on `main`, so a failure there comes from the change under review. Anything with an outcome that nobody has seen yet runs privately: a new seed, and all of the live mode, because it isn't repeatable. A seed that fails at night is never added to the public list before its fix.

### 5.10 How findings are handled

This applies to every item from the first day, before any suite exists (09-P0-1).

1. **Stop and keep it private.** Whoever sees an unexpected failure decides one thing: could someone gain, lose or see something they should not? If yes, or if unsure, it is a security finding. It isn't written in a public issue, pull request, commit, branch name, CI log, artifact or plan, not even as a hint.
2. **Report it** as a private advisory at the address in [SECURITY.md](../../../SECURITY.md), with the failure file, the affected versions and features, and the shrunk steps. Agents hand it to the maintainer in their private report.
3. **Confirm and rate it** within the private advisory: reproduce, find the cause, look for the same cause elsewhere, rate by effect on a site that has the feature on.
4. **Fix it privately** in the advisory's temporary private fork. GitHub's documentation says status checks don't run there, so the suites run on the private runner (S4) and the result is written in the advisory.
5. **Merge the fix**, with a neutral title that says what is now true. The maintainer decides on patches for released versions and on the time of publication, as SECURITY.md says.
6. **Commit the regression test with the fix or after it**, never before. Its name states the correct behavior. Its seed joins the public list then.
7. **Publish the advisory** when the maintainer decides, and note the change in the changelog.
8. **Ordinary bugs** (a wrong label, a slow page, a missing hint) become normal issues and pull requests, with the failing test first.

**First run in private.** The suites are public once merged, and anyone can run them with seeds of their own. So P5, P6, 09-P0-2 and 09-P4-4 are built on a private branch and first run on the private runner or the author's machine, against `main` and with a share of the random budget (at least 10,000 scenarios for a P5 area, all callers for a P6 item). The public pull request opens when the suite passes. No draft pull request, public branch or CI run shows an earlier state.

**What the public can see of progress.** The boxes of P5 and P6 are ticked together at the end of the phase, or in groups the maintainer chooses, not one by one, so a box that stays open says nothing about an area. There are no skipped tests, "known failure" lists, "not covered yet" lists or allowlists that point to a finding; what isn't proven yet is reported to the maintainer.

**Tests of the tools use toys.** The checks of P1 to P3 run on small sample systems made for the purpose, or on journeys that existing suites already cover.

### 5.11 Independence

| Role | Writes | Doesn't see |
| --- | --- | --- |
| Kit and scenario builders | P1, P2, P5 | Sealed defects, the second oracle |
| Fake provider and bank builder | P3 | Our Stripe and ACH code while writing |
| Oracle author | P4 rules | Product code; reads the documentation only |
| Matrix authors | Expected access | The action's code before the first comparison |
| Sealed author (S4) | Planted defects, second oracle | Must not have built any of the above |

Agents can fill the roles; one agent never fills two for the same area.

## 6. Work

63 items in 8 phases. P0 first; P1, P3, P4 and P6 can then run side by side. An item's checks include the suites it adds passing on `main`; what happens when they don't is in 5.10.

What is useful when, so the work can stop after any row:

| After | Items | What there is |
| --- | --- | --- |
| Step 1 | 09-P0-1, 09-P6-1 to 09-P6-4 (5 items) | The surface of every module counted, and the first money modules probed by every kind of caller |
| Step 2 | 09-P0-3, 09-P1-1 to 09-P1-4, 09-P3-1, 09-P3-2, 09-P4-1 to 09-P4-3, 09-P5-1 (11 more) | One-time checkout on one server against a provider that fails in every way, judged by the oracle. The kit is ready for 07 and 12 |
| Step 3 | 09-P6-14, 09-P6-15, 09-P6-8, 09-P6-9, 09-P6-12 | All money modules: callers, owners, tenants, marked values, signed notices and links |
| Step 4 | 09-P0-2, P2, 09-P5-14, 09-P7-1 | Two servers, stops at every step, and the pull request job |
| Step 5 | The rest of P3, P5 and P6, each item useful alone | Every money area and every module |
| Step 6 | The rest of P7 | Nightly runs, the score and the guide |

The order follows what an item needs: one-time checkout comes first in P5 because the other areas reuse its runner, and the modules within P6 go by alphabet or by family.

### P0 Rules, proof of approach, money rules

Goal: agree how findings are handled, and prove the two risky technical ideas before building on them. Entry: this plan is approved.

- [ ] **09-P0-1 Write down how findings are handled** (size S)
  - Build: `docs/engineering/security/handling-findings.md` from 5.10, a pointer from `SECURITY.md` and `AGENTS.md`, and a line in `.github/pull_request_template.md` that asks authors to report security findings privately.
  - Checks: the maintainer confirms that private vulnerability reporting is on and that the page matches what they want to do. The page names no past or present finding.
- [ ] **09-P0-2 Prove the stepped cluster on one operation** (size M; needs S1 for PostgreSQL, or adds that option to `TestDatabase` in agreement with project 02)
  - Build: a throwaway-quality test on a private branch (5.10): two `OrchardTestHost`s on one PostgreSQL database and one data folder, YesSql's connection factory wrapped through the tenant's `IStore.Configuration`, `IClock` replaced, a simulated lock, and one operation of several steps, with a stop before and after each commit.
  - Checks: 50 different schedules, each run 20 times; record the share that gives the same trace, the time per scenario, and the time to restore the tenant from a template. Go on when at least 95% repeat. Otherwise write what breaks repeatability and choose: more boundaries, or repeat by recorded trace only.
  - The list of waits that stay in real time (section 8) and the numbers go into section 12 of this plan; what the operation itself did goes to the maintainer. They replace guesses in 09-P7-1 and 09-P7-2.
- [ ] **09-P0-3 Write the money rules from the documentation** (size M; oracle author)
  - Build: `docs/engineering/commerce/money-rules.md`: R1 to R20 in full, each with its records, its formula, its exceptions, the time limit for R19, and links to the sentences it comes from. A list of unclear sentences for the maintainer.
  - Checks: a second reader who also has only the documentation computes five worked examples per rule and gets the same answers. No product type is named except where the documentation names it.

Exit check: the page of 09-P0-1 is merged, 09-P0-2 has numbers and a go or a changed approach (P2 waits for it, P1, P3, P4 and P6 don't), and the maintainer answered the unclear sentences or parked them.

### P1 Simulation kit (S2 core)

Goal: the core that 07, 09 and 12 share. Entry: 09-P0-1. If 07 or 12 starts first, that project builds P1 as written here.

- [ ] **09-P1-1 Random source, clock and event queue** (size M)
  - Build: project `tests/CrestApps.OrchardCore.Testing.Simulation`; `SimulationSeed`, `SimulationRandom` with named streams, `VirtualClock`, `SimulationQueue`, and generators for amounts, quantities, dates and choices with weights; `SimulationClock : IClock` in `CrestApps.OrchardCore.Testing`.
  - Checks: the generator matches its published test vectors on Linux and Windows; adding a draw to one stream leaves the others equal; events at the same time run in order of entry; timers and `Task.Delay` created through `TimeProvider` fire in virtual time; `IClock` and `TimeProvider` show the same moment; an architecture test proves the project references nothing of ours.
- [ ] **09-P1-2 Scheduler and fault plan** (size M; needs 09-P1-1)
  - Build: `SimulationScheduler` with yield points, blocked actors and a recorded trace; `FaultPoint`, `Fault`, `FaultPlan` with kinds registered by name; replay by trace; `SimulatedDistributedLock` in `CrestApps.OrchardCore.Testing`, expiring by the virtual clock.
  - Checks: two actors that add to one unprotected counter lose an update for some seed among 100, always the same seeds; the same scenario gives the same trace 1,000 times (A1); an actor blocked on a semaphore doesn't stop the run; an actor that never ends fails the run with its last yield point named.
- [ ] **09-P1-3 Scenarios, shrinking and failure files** (size M; needs 09-P1-2)
  - Build: `Scenario<TOperation>`, `ScenarioRunner`, `ScenarioShrinker`, `IScenarioSimplifier`, `FailureFile`, the replay variable, and an assertion that prints the seed, the rule and the shrunk operations.
  - Checks: ten toy systems with one planted defect each (lost update, double send, missing expiry, wrong order, off by one in rounding...) are all found within 1,000 scenarios; each shrinks to at most 6 operations; one more toy with a scenario type and simplifier of its own shrinks too; the file replays in a new process; a file of another kit version is refused with a clear message.
- [ ] **09-P1-4 Two samples and a guide for the other projects** (size S; needs 09-P1-3)
  - Build: `docs/engineering/testing/simulation-kit.md`; sample 1, callers and agents as pure events over a simulated week (for 07 and 12); sample 2, a toy service on a SQLite store with `IClock` and `IDistributedLock`, called by two actors, which shows how to run real services without the cluster.
  - Checks: sample 1 agrees with the Erlang C waiting probability within the sample's own confidence interval; the needs that 07 lists in its section 10 and 12 in its item 12-P2-3 each point to a sample or a type; what is missing becomes an item before they start.

Exit check: A1 holds, and both samples run in under a minute in the unit test job.

### P2 Test cluster

Goal: real sites on several servers that can fail anywhere. Entry: 09-P0-2 decided the approach.

- [ ] **09-P2-1 Options on the test host** (size S)
  - Build: `OrchardTestHostOptions.SharedDataPath` (the owner deletes it, and the database: today each host on SQL Server creates and drops one of its own), use of S1's PostgreSQL choice, and a documented set of production settings that a cluster passes through the existing `Configuration`; existing suites keep their defaults.
  - Checks: every existing suite passes unchanged; a second host on the same folder and database serves the tenant the first one set up, and a user signed in on one is signed in on the other.
- [ ] **09-P2-2 `TestCluster` in stepped mode** (size M; needs 09-P1-2, 09-P2-1)
  - Build: project `Testing.Cluster`; servers, clock per server, clients that pin or alternate servers, tenant templates and restore for PostgreSQL.
  - Checks: a document that server 1 saves is read by server 2, and a client pinned to a server reaches only that one; restoring a template gives the same table counts and a site that answers; the time to restore is recorded.
- [ ] **09-P2-3 Database faults** (size M; needs 09-P2-2)
  - Build: wrapped connection, command and transaction for PostgreSQL, SQL Server and SQLite with the faults of 5.4, and a statement recorder per request.
  - Checks: a commit whose answer is lost is in the database; one stopped before is not; a raised deadlock and serialization failure carry the driver's own error codes; with no faults, the Commerce integration tests pass on the wrapper.
- [ ] **09-P2-4 Lock, cache and HTTP faults** (size M; needs 09-P2-2)
  - Build: a simulated cache on the virtual clock, fault decorators for the lock and the cache, simulated and real, and the guard of 5.4 for clients made outside the factory.
  - Checks: one contract suite of at least 20 cases (wait, expiry while held, release after expiry, no-wait) passes on the simulated lock, the local lock and Redis; cache expiry equals Redis's to the second; a client made with `new HttpClient()` that calls an outside address is refused and named.
- [ ] **09-P2-5 Stopping a server in stepped mode** (size M; needs 09-P2-3, 09-P2-4)
  - Build: `StopServer` at any fault point: the server's connections die, its open transactions roll back, its locks stay until they expire; restart with the same data.
  - Checks: after a stop inside a lock, the other server waits exactly the lock's remaining virtual time; no later statement of the stopped server reaches the database; a restarted server serves requests.
- [ ] **09-P2-6 Servers as processes** (size M; needs 09-P2-1)
  - Build: `Testing.Node`, start-up by settings over the command line, readiness, kill, log capture without secrets, and the TCP relay for Redis and the database.
  - Checks: killing a server during a slow request ends the process within a second and leaves the database usable; cutting Redis for 30 seconds and restoring it brings both servers back; no process or port is left after a failed test.
- [ ] **09-P2-7 Background work on several servers** (size M; needs 09-P2-2)
  - Build: `BackgroundWorkDriver` for `IBackgroundTask` schedules and, once PR #1706 is merged, for jobs; a run can start twice, late, or stop halfway.
  - Checks: a toy task due every hour, on two servers over 24 virtual hours, is offered to a server 24 times; the driver can start it twice, late, or stop it halfway, each on request; any registered task can be started by name in a scenario.
- [ ] **09-P2-8 SQL Server leg** (size S; needs 09-P2-3, S1)
  - Build: template by backup and restore, and the same cluster tests on SQL Server.
  - Checks: all P2 checks pass with `CRESTAPPS_TEST_SQLSERVER_CONNECTION` set.

Exit check: a toy module (an endpoint that locks, writes, calls outside and queues work) runs in both modes on two servers, with a stop at each fault point, on PostgreSQL and SQL Server.

### P3 Fakes of the outside world

Goal: a provider and a bank that remember, and can disagree with the site. Entry: 09-P1-1. The builder works from Stripe's and the format's documentation, not from our code; the list of calls we need comes from the script in section 2.

- [ ] **09-P3-1 Fake Stripe: customers, methods and payment intents** (size L; needs 09-P1-1)
  - Build: project `Testing.Payments`; the server, its ledger, idempotency keys, customers, payment methods, payment intents with every state, client-side confirmation with 3-D Secure, declines, partial capture, cancel, search; its own faults (5.5); the handler that points a site's named client at it.
  - Checks: Stripe.net talks to it without special code except the address; the same key returns the same result, an error too; the same key with another amount is refused; a request that failed validation leaves its key free; an unknown path or parameter is an error; an intent can't be captured twice or beyond its amount.
- [ ] **09-P3-2 Fake Stripe: refunds, disputes and notices** (size M; needs 09-P3-1)
  - Build: refunds with delayed success and failure, refunds made at the provider, disputes, signed notices with ids, repeats, reordering and delays, and the event types our webhook lists.
  - Checks: Stripe.net's own signature check accepts the notices and refuses a changed body or an old timestamp; refunds never exceed the charge.
- [ ] **09-P3-5 Contract suite against Stripe's test mode** (size M; needs 09-P3-2; a test key for the live half)
  - Build: at least 35 scenarios on payments, refunds, disputes, idempotency and search that run on the fake, on recordings and, with `CRESTAPPS_STRIPE_TEST_KEY`, on test mode; a recorder that removes ids of the account, keys, names and addresses; the script that lists the fields our code reads; a list of known differences.
  - Checks: A3. A test refuses recordings that hold a key, an e-mail address or an account id. The suite refuses to start with a live key.
- [ ] **09-P3-3 Fake Stripe: subscriptions and billing time** (size L; needs 09-P3-5)
  - Build: products, prices, coupons, subscriptions, schedules, trials, invoices, failed payments with retries, plan changes, pause, end; driven by the virtual clock.
  - Checks: a monthly plan over 13 virtual months gives 13 invoices, also when it starts on the 31st; a trial bills nothing before its end; each event names the invoice it belongs to; at least 15 contract scenarios join 09-P3-5, on test clocks.
- [ ] **09-P3-4 Fake Stripe: transfers, accounts, setup and terminals** (size M; needs 09-P3-5)
  - Build: connected accounts and their states, transfers and reversals, setup and hosted pages, readers with a card shown, taken away or lost.
  - Checks: a transfer never exceeds the fake balance; the same key never moves money twice; every call our code makes in the money suites is answered by the fake; at least 10 contract scenarios join 09-P3-5.
- [ ] **09-P3-6 Fake bank** (size M; needs 09-P1-1; confirm the return rules first, see section 12)
  - Build: accounts, a file reader and writer of its own, settlement by the banking calendar, returns by reason and time limit, corrections, returns after settlement, duplicate and malformed files. An EFT mode is a follow-up item after PR #1711 merges.
  - Checks: it reads every golden ACH file of the unit tests with the same totals; files it writes are read by the site without an error; money in all fake accounts together never changes.
- [ ] **09-P3-7 Fake transfers and carriers of side effects** (size S; needs 09-P3-1, 09-P2-4)
  - Build: the transfer calls of the Plaid path with its notices, stubs for the other outside calls of the money modules (carrier, tax and agent feed services), and recorders for e-mail, text messages, outgoing webhooks and files that can fail.
  - Checks: every named HTTP client of the money modules points at a fake in the cluster; a run without a fake for one fails with its name.

Exit check: the existing Commerce and Banking journeys run against the fakes, and the fakes' ledgers agree with ten orders worked out by hand.

### P4 Money oracle

Goal: a judge that shares no code with what it judges. Entry: 09-P0-3.

- [ ] **09-P4-1 Facts and conservation rules** (size M; needs 09-P0-3; oracle author)
  - Build: project `Testing.MoneyOracle`; records for charges, refunds, transfers, payments applied, orders, issues, balances and their entries; R1 to R5, R17, R18, R20; a report that shows both sides of a broken rule.
  - Checks: for each rule, at least 5 correct and 5 wrong hand-made fact sets give the right verdict; amounts use whole minor units per currency; an architecture test proves the project references nothing of ours.
- [ ] **09-P4-2 Stock, numbers, billing, pay and endings** (size M; needs 09-P4-1; oracle author)
  - Build: R6 to R16 and R19.
  - Checks: as above; R8 tells a gap from a number still in use by an open transaction; R19's limits come from `money-rules.md`, not from the code's settings.
- [ ] **09-P4-3 Read the facts from a site** (size M; needs 09-P4-1, 09-P3-2; scenario builder)
  - Build: project `Money.SimulationTests` with readers that turn records and API answers into facts, for checkouts, orders, transactions, refunds, issues, stock and balances, and readers for the fakes' ledgers. Each later P5 item adds the readers of its area.
  - Checks: for ten recorded journeys, facts read from the records equal the ones read from the API; 09-P5-13 turns on a test that fails for a record type that holds moved money and has no reader; until then the uncovered ones are reported to the maintainer.
- [ ] **09-P4-4 Test the oracle on a whole site** (size S; needs 09-P4-2, 09-P4-3)
  - Build: 30 changes made straight in the database after a clean run (an amount, a missing refund, a second charge, a hold left behind, a repeated number).
  - Checks: all 30 are reported with the right rule; 200 clean runs report nothing.

Exit check: the oracle is silent on ten clean journeys, and on the reference company's money (S3) once it exists.

### P5 Money scenarios

Goal: A4, A5 and A6. Entry: 09-P3-2, 09-P4-3 and P1 for the first item; two servers need P2; later items need the fakes they name. Each item brings its model, operations, fact readers, sweep and random scenarios for its area. Unless it says otherwise, an item runs every operation alone, twice at once and mixed, on one server and on two, with every fault kind of 5.4 at every step, plus 10,000 random scenarios, and first in private (5.10). The items below name only what is special to the area.

- [ ] **09-P5-1 One-time checkout on one server** (size L; needs 09-P1-3, 09-P3-2, 09-P4-2, 09-P4-3)
  - Build: the runner that joins one `OrchardTestHost`, fake, clock and oracle; operations of the first two rows of 5.6; the sweep driver; the faults that the fake provider can cause.
  - Checks: the sweep lists every provider call and notice it reached for each operation and for the scheduled work; R1 to R5, R7, R8 and R19 hold for all of them and for the random scenarios; a mistake planted in the runner's own copy of the fake is found and shrunk.
- [ ] **09-P5-14 One-time checkout on several servers** (size M; needs 09-P5-1, 09-P2-5, 09-P2-7)
  - Build: the same operations on the cluster, with database, lock, cache, clock and server faults, and scheduled work on either server.
  - Checks: the same rules; the sweep's list now holds every fault point of 5.4 that the operations reach; the time per scenario and the size of the pull request subset are recorded.
- [ ] **09-P5-2 Refunds, returns and disputes** (size M; needs 09-P5-14)
  - Build: refund operations from staff, API, return, provider and failed checkout; disputes.
  - Checks: R2, R3, R7 and R19; every order of the operations ends with equal lists on both sides.
- [ ] **09-P5-3 Balances and codes** (size M; needs 09-P5-14)
  - Build: gift cards, store credit, loyalty, account terms and coupons.
  - Checks: R5 and R6; a refund returns to the balance it came from in the documented order.
- [ ] **09-P5-4 Stock** (size M; needs 09-P5-14)
  - Build: holds, locations, bundles, backorders, returns, counts and transfers during sales.
  - Checks: R7; no hold survives its order by more than the documented time; rebuilding a stock item from its movements changes nothing.
- [ ] **09-P5-5 Subscriptions and installments** (size M; needs 09-P5-14, 09-P3-3)
  - Build: agreements over 24 virtual months, plan changes, installment plans with saved cards.
  - Checks: R1, R4, R9 and R19; month ends, leap day and daylight saving changes included.
- [ ] **09-P5-6 Debts, bookings and what a sale grants** (size M; needs 09-P5-2)
  - Build: pay links, invoice payments, partial payments, automatic charges, booking deposits and balances, donations, memberships, downloads, tenant plans.
  - Checks: R1, R2, R15, R16 and R17.
- [ ] **09-P5-7 Registers** (size S; needs 09-P5-2, 09-P3-4)
  - Build: shifts, cash, reader payments, split payment, returns and close, two registers at one location.
  - Checks: R1, R3, R7 and R11.
- [ ] **09-P5-8 Vendor payouts** (size S; needs 09-P5-2, 09-P3-4)
  - Build: earnings, holds, payouts by schedule and by hand, refunds before and after payout.
  - Checks: R10 and R19.
- [ ] **09-P5-9 Payroll and money out** (size L; needs 09-P5-14, 09-P3-6, 09-P3-7, 09-P4-2)
  - Build: pay run to statements, disbursements, bank file, transfer, check; returns and corrections; a new attempt.
  - Checks: R12, R13 and R19; the fake bank's credits per person equal their net pay for 100 staff over 6 pay runs with returns.
- [ ] **09-P5-10 Customer bank debits** (size M; needs 09-P5-9, 09-P5-6)
  - Build: authorization, small deposits, debit, file, clearing, return, presenting again, payment by card meanwhile.
  - Checks: R1, R13, R14 and R15.
- [ ] **09-P5-11 Other doors and plumbing** (size M; needs 09-P5-2)
  - Build: the commerce API with repeated and reused idempotency keys, agent checkout, tools that charge or refund; number series with 20 writers; 10,000 inbox notices with repeats on two servers; leased queues.
  - Checks: R8, R18 and R19; every accepted notice ends processed or in front of a person; the inbox returns to empty.
- [ ] **09-P5-12 Launch-day rush** (size M; needs 09-P5-4, 09-P2-6)
  - Build: buyers with their own addresses, carts and patience, arriving in a burst at live servers; stock from 1 to 500 units; scheduled work and a stock receipt during the rush; a table of outcomes per buyer and reason.
  - Checks: A6. The figures are published only as measurements of a named machine, in the test's own page, with the commit.
- [ ] **09-P5-13 Live kills and outages** (size M; needs 09-P2-6, 09-P2-7, 09-P5-2)
  - Build: the areas above in live mode with random kills, Redis and database cuts for an hour of real time; an importer that turns a failed history into a stepped scenario; the reader coverage test of 09-P4-3.
  - Checks: 20 hours of runs in total without a broken rule; a planted defect of static state in the toy module of P2 is found here and not in stepped mode.

Exit check: A4 for every area, and the nightly count toward A5 has started.

### P6 Access matrix

Goal: A7 to A12. Entry: 09-P0-1. Independent of P1 to P5 except where noted. The money modules go first, in alphabetical order, because PR #1319's endpoint reading already enables them in one tenant. Each item's comparison with behavior happens in private first (5.10).

- [ ] **09-P6-1 Read the surface of a running site** (size M)
  - Build: project `Access.Tests`; `AccessSurface` for endpoints, hubs and their methods, tools, MCP, A2A and WebMCP; feature sets that together enable every CrestApps feature; stable keys. If PR #1319 is merged, move its endpoint reading here and let its rate-limit test use it.
  - Checks: the sets cover every CrestApps feature id the host lists, and the run names those they can't; hub methods equal what a SignalR client can invoke; the count per module is printed and compared with section 2.
- [ ] **09-P6-2 Matrix format, and the entries of Accounts.B2B to Inventory** (size M; needs 09-P6-1; matrix author)
  - Build: the JSON format with a schema, one line per entry, a reader, the two-way comparison, and the entries for the first 15 money modules of section 2 by alphabet (about 330 surfaces).
  - Checks: every `Public` entry has a reason; a second reader checks a random 20% against the documentation.
- [ ] **09-P6-3 Callers and requests** (size M; needs 09-P6-1)
  - Build: the callers of 5.8, each created through the site's own user and role services; request builders from forms, API descriptions and examples; the paired allowed call; the write check with the recorder of 09-P2-3, or YesSql document counts until it exists.
  - Checks: on a sample module with one planted endpoint of each access kind, all verdicts are right; a request that fails validation for both callers is reported as "not proven", never as refused.
- [ ] **09-P6-4 Probe Accounts.B2B to Inventory** (size L; needs 09-P6-2, 09-P6-3)
  - Build: seeded objects per module, examples for commands, and the run for all callers.
  - Checks: A8 and A9 for these modules.
- [ ] **09-P6-14 Entries of Invoicing to Webhooks** (size M; needs 09-P6-2; matrix author)
  - Build: the entries for the other 16 money modules (about 490 surfaces).
  - Checks: as 09-P6-2.
- [ ] **09-P6-15 Probe Invoicing to Webhooks** (size L; needs 09-P6-4, 09-P6-14)
  - Build: the objects and examples of these modules, and the run for all callers.
  - Checks: A8 and A9 for these modules.
- [ ] **09-P6-8 Owners, other customers and other tenants** (size M; needs 09-P6-15)
  - Build: the owned object kinds of the money modules (5.8) with two of everything; swapped ids in routes, queries, bodies and nested objects; guest and link tokens moved between objects, expired, reused and from another tenant; a member removed from an account. The module items below register the kinds of their modules in it.
  - Checks: A10 for reading and changing; the answer for "not yours" equals the answer for "doesn't exist" where the entry says 404.
- [ ] **09-P6-9 Marked values in every response** (size M; needs 09-P6-8)
  - Build: markers in all private fields, a scanner for HTML, JSON, PDF, spreadsheets, hub messages, tool results, webhooks, e-mails, files and logs, encoded forms included; list, search, sort, count and export probes.
  - Checks: A10 for leaks; a leak planted in the sample module is found in each of the ten output kinds; tax ids, bank numbers and codes never appear in logs for any caller.
- [ ] **09-P6-12 Notices from outside and links with a token** (size M; needs 09-P6-3)
  - Build: a case table for every endpoint of kind `ProviderSignature`, `LinkToken` and `ApiKey`: missing, wrong, old, repeated and moved signatures; tokens cut, changed, expired, used twice and from another tenant; bodies over the size limit.
  - Checks: nothing is stored or changed for a refused notice; a repeated one changes nothing more; each such endpoint in the matrix has a test for each case that applies, and a new one without them fails.
- [ ] **09-P6-5 Contact Center, telephony and messaging** (size L; needs 09-P6-8)
  - Build: entries, objects, owned kinds and examples for Consent, ContactCenter, DncRegistry, the Omnichannel modules, PhoneNumbers.Verifications, Telephony, Telnyx and Workforce.ContactCenter (about 370 surfaces).
  - Checks: A8 and A10; A9 at 90% or more.
- [ ] **09-P6-6 Staff and workforce** (size L; needs 09-P6-8)
  - Build: the same for Approvals, Scheduling, Skills, Staff, Teams, TimeTracker, Waivers and Workforce (about 280 surfaces).
  - Checks: as above; A9 at 100% where the entry touches pay, bank or personal data of staff.
- [ ] **09-P6-7 AI and data** (size L; needs 09-P6-8)
  - Build: the same for the AI modules, ContentTransfer, DataConnectors, NLWeb and Reports (about 310 surfaces; the tools themselves are 09-P6-11).
  - Checks: as 09-P6-5.
- [ ] **09-P6-16 Service work** (size L; needs 09-P6-8)
  - Build: the same for Agreements, Assets, Calendars, Dispatch, Fulfillment, KnowledgeBase, Proposals, ServiceLevels, Signatures, Tickets and WorkOrders (about 280 surfaces). PSA modules join when PR #1558 merges.
  - Checks: as 09-P6-5.
- [ ] **09-P6-17 Learning and surveys** (size L; needs 09-P6-8)
  - Build: the same for Learning with its sub-modules and Surveys (about 270 surfaces).
  - Checks: as 09-P6-5; A9 at 100% where the entry touches grades or answers of a person.
- [ ] **09-P6-18 Everything else** (size L; needs 09-P6-8)
  - Build: the same for all remaining modules, tenant hierarchy included (about 280 surfaces).
  - Checks: as 09-P6-5; every CrestApps module now has a matrix file, or none because it exposes nothing.
- [ ] **09-P6-10 Hubs** (size M; needs 09-P6-5, 09-P6-7, 09-P6-16)
  - Build: connect and call each method as each caller; subscribe to groups of others; stay connected while the user's rights change; two servers with the backplane.
  - Checks: every method has an entry; no caller receives a message of a group they may not join; for each hub, a changed right takes effect within the time its documentation page states.
- [ ] **09-P6-11 AI tools through every door** (size M; needs 09-P6-9)
  - Build: each tool called through a chat session with a scripted model, over MCP and WebMCP, by a user, a visitor, an API key and an agent profile; arguments that name another person's records; tools that need approval; MCP resources and prompts.
  - Checks: A11; the decision equals the rule in the tool list for each caller; a refused tool changes nothing; no marked value of others in a result.
- [ ] **09-P6-13 Turn the rule on for new code** (size S; needs 09-P6-5, 09-P6-6, 09-P6-7, 09-P6-10, 09-P6-12, 09-P6-16, 09-P6-17, 09-P6-18)
  - Build: `AccessSurfaceCoverageTests` in the pull request run for all modules (each module's file already guards that module from its own item on), the failure text with the entry to add, the guide `docs/engineering/testing/access-matrix.md`, and the rule in `AGENTS.md` beside "Every endpoint checks a permission".
  - Checks: A12 with a module that exists only in the test; an entry for a removed endpoint fails too.

Exit check: A7 to A12.

### P7 Runs, score and upkeep

Goal: A13 to A15, and suites that other people can use. Entry: 09-P5-14 or 09-P6-4, whichever comes first.

- [ ] **09-P7-1 The pull request and merge queue jobs** (size S; needs 09-P5-14, 09-P6-4)
  - Build: job "Money and access tests" in `.github/workflows/build_and_test.yml` with a PostgreSQL service, Linux only; the larger stepped set under `long-suites`; no live mode and no new seeds; suites that exist before this item run in the existing integration job; the fixed seed list; times per suite in the job summary.
  - Checks: A14 over 20 runs. The change touches only a workflow, so its pull request carries the `full-ci` label.
- [ ] **09-P7-2 The nightly run** (size M; needs 09-P7-1, S4)
  - Build: the private runner's job with new seeds, a time budget shared between areas, deduplication by rule and shrunk scenario, and a private notice to the maintainer. A public job only if Q2 is decided otherwise.
  - Checks: a planted failure reaches the maintainer once, with a file that replays on another machine; the count toward A5 is kept per area and database.
- [ ] **09-P7-3 Score with planted defects** (size M; needs 09-P7-2, S4)
  - Build: the format of a planted defect (a patch, the commit it applies to, area, critical or not), a runner that builds and runs the suites on each, and the score. Ten open examples on the toy module of P2 live in this repository; the sealed ones don't.
  - Checks: A2 and A13; patches that no longer apply are reported and replaced, not dropped.
- [ ] **09-P7-4 Second oracle** (size S; needs 09-P4-2, S4)
  - Build: the sealed author writes the rules again from the documentation; the runner compares both verdicts on the same facts.
  - Checks: no disagreement over 10,000 fact sets; each one found on the way led to a corrected rule or a clearer sentence in the documentation.
- [ ] **09-P7-5 Guide and skill for authors of new modules** (size S; needs 09-P6-13, 09-P5-2)
  - Build: `.agents/skills/crestapps-money-and-access-tests/SKILL.md`: how to add a payment provider, a balance, a record with an amount, a hub or an endpoint, and which suite needs what; rows in `building-blocks.md` for the kit, the cluster and the matrix.
  - Checks: an agent that only read the skill adds a toy tender provider and a toy endpoint with their scenarios and entries.

Exit check: A13, A14 and A15, and one month of nightly runs whose open failures are all known to the maintainer.

**Items:** P0 3, P1 4, P2 8, P3 7, P4 4, P5 14, P6 18, P7 5: 63 in all (12 S, 39 M, 12 L).

## 7. Tests

**What builders write.** The suites are the product here, so every item also tests its own tool: a planted mistake it must find and a clean case it must not report. No item adds or changes a screen, so no Playwright journey, UX checklist or user manual page is due. Fixes that come out of the work follow `AGENTS.md` in their own pull requests, screens included.

**What builders do not see** (kept by S4)

- At least 60 planted defects in money and access code. The author picks them; this plan doesn't say how.
- The second oracle (09-P7-4).
- The random seeds and results of nightly runs, until a fix lands.
- A sample of access expectations written by a third author for 50 random surfaces, compared with the matrix.

**How a reviewer judges an item.** Run its replay file, read its planted mistakes, and check that a rule names a documentation sentence and not a line of code.

## 8. Risks and the hardest part

**The hardest part is repeatability.** A whole site has thread pools, caches and database waits that a seed doesn't control. The answer is to control only the boundaries, record the order that happened, replay the record, and measure the replay rate (09-P0-2, A2). If the rate stays low, the sweep still works, because it needs one actor and one fault at a time.

**The second hard part is real time inside libraries.** A pause, a timeout, an expiry or a cookie's age inside a library doesn't always read our clock. In stepped mode the fakes answer such a wait at once instead of letting it run out, and 09-P0-2 lists what still waits in real time. One is known: between its retries Stripe.net waits 0.5 to 5 seconds on the real clock, and it always retries a lost connection, so sweeps and their time budget count that wait; an answered error can be kept from a retry with `Stripe-Should-Retry: false` where the retry isn't what is tested. What depends on those waits is tested in live mode only.

| Risk | What we do |
| --- | --- |
| The fake provider is wrong in the same way as our code, or leaves out what the real one does | Another author, written from the provider's documentation, compared with test mode on every field we read; unknown parameters are errors |
| The oracle copies the code's mistakes | It may not reference our code; its author reads only the documentation; a second one is sealed |
| Runs are too slow to reach a million operations | Measure in 09-P0-2; batch scenarios on one site; spread A5 over nights; tenant templates |
| Random failures annoy contributors | Fixed seeds in public CI, new ones at night in private; false alarms are counted (A13) |
| A public log, branch or open box reveals a defect | 5.9 and 5.10; public jobs run only repeatable scenarios that pass on `main`; suites run in private first; boxes are ticked in groups |
| A stranger runs the published suites with new seeds | Each area gets its share of the random budget in private before its suite is published, and the nightly runs keep going |
| The matrix becomes a list people update without reading | Entries need a reason for `Public`; the failure text asks who should be able to call it; the sealed sample checks the result |
| Large open pull requests move the ground | P1, P3 and P4 don't touch product code; P5 and P6 items check for open pull requests at their start and wait for those that change their module |
| Simulated lock is kinder than Redis | One contract suite for both, and the live mode |
| A test talks to a live account | Live keys are refused by prefix; outside addresses are refused in every site a scenario runs on (5.4) |

## 9. What needs a person

| What | Who | Blocks | Can go on without it |
| --- | --- | --- | --- |
| Confirm that private vulnerability reporting is on, and who may see advisories | Maintainer | Any comparison with behavior (09-P0-2, 09-P5-1, 09-P6-2) | P1, P3, 09-P4-1, 09-P4-2 |
| Receive, rate and time the publication of findings | Maintainer | Each finding's step 5 and 7 | Other areas |
| A Stripe test-mode key, and a Plaid sandbox key if wanted, kept outside the public repository | Maintainer | Live half of 09-P3-5 | The fake, from documentation, marked "not yet compared" |
| A private place and runner for nightly runs and sealed checks (S4) | Maintainer, with project 02 | 09-P5-12, 09-P5-13, 09-P7-2 to 09-P7-4 | First private runs of P5 and P6 on the maintainer's or an agent's machine |
| Answers to unclear money rules | Maintainer | The rule in question | The other rules |
| Review of `Public` and `SignedIn` entries of the money modules | Maintainer or someone who knows the shops | Merge of 09-P6-2 and 09-P6-14 | Drafts and probes |
| A named machine for the rush figures | Maintainer | Publishing figures for A6 | Correctness part of the rush |

No licence, purchase, customer data or professional opinion is needed. An independent penetration test by a firm would be a useful addition and is not part of this plan.

## 10. Dependencies and shared work

| Shared work | Relation |
| --- | --- |
| S1 Databases (project 02) | PostgreSQL in `OrchardTestHost`. If it isn't there when 09-P0-2 starts, that item adds the option in agreement with 02 |
| S2 Simulation kit | Owned here: P1 (with the two Orchard adapters), and the site half in P2. 07 needs P1, plus P2 for its two-node and whole-site lanes. 12 needs only P1. Any smaller user listed in 5.2 takes the clock from here and doesn't write its own. If another project starts first, it builds the P1 items it needs as written and this project continues. The kit is a test library: a simulation that ships in a product (such as a staffing check a planner uses) is that module's own code |
| S3 Reference company (project 04) | Used as a realistic start state for long runs once it exists; the generators of P5 don't wait for it |
| S4 Sealed checks (project 02) | Planted defects, second oracle, private runs |
| S6 Ledger feed (project 10) | Its events become one more side for R2 when it exists. No posting path here |
| Project 01 | Figures on a pay statement are theirs; from the finished statement on it is ours |
| Project 02 | Compares the base and the branch of a pull request, and may run our suites on both sides |
| Project 07 | Shares the kit and, if useful, the live cluster. Its rule that every outbound path passes one gate is enumerated there |
| PR #1319, #1558, #1706, #1711 | See the table in section 2 |

## 11. Open questions

| # | Decision needed | Recommendation | By default |
| --- | --- | --- | --- |
| Q1 | Who may read security findings besides the maintainer, and may agents open private advisories themselves? | Agents write the private report; the maintainer opens the advisory | As recommended |
| Q2 | Do nightly, live and first runs happen in a private repository, or in public with results hidden? | Private. Hiding results in public logs is easy to get wrong | Private, or on a local machine until it exists |
| Q3 | What share of buyers may be refused while units remain in the rush? | Decide after the first measurement. Suggested starting point: at most 1% of buyers who try three times | The figure is reported without a limit |
| Q4 | Order for the work after P0 | Steps 1 and 2 of section 6 side by side: they need the fewest items before the first run | As recommended |
| Q5 | Should new modules declare access on the endpoint itself, with the matrix generated from it? | Not now. Look again when 09-P6-13 has run for a few months | Matrix files only |
| Q6 | How long after a fix is an advisory published? | Decide per advisory; the usual reason to wait is a released version without the fix | The maintainer decides each time |
| Q7 | Do ordinary money bugs that harm nobody go public as issues? | Yes, once the maintainer or a second reader agrees that they harm nobody | Private when unsure |
| Q8 | Are the suites of P5 and P6 public at all, or do they stay in the private place? | Public once they pass, so contributors are protected by them and can read a failure | As recommended |

## 12. Assumptions and what was not verified

- Nothing was built or run for this plan. All statements about code come from reading it at the commits named above.
- Counts come from a text script. Actions inherited from base classes, routes added by packages and hub methods from CrestApps.Core are not all in them. 09-P6-1 replaces them.
- YesSql 6.3.0 documents a settable connection factory and isolation level on `IStore.Configuration`. That changing the factory after Orchard Core built the store affects all later sessions is an assumption for 09-P0-2.
- That `HttpClient.DefaultProxy` reaches every client made outside the factory is documented .NET behavior for clients without a handler of their own; 09-P2-4 proves it for the packages we use.
- That two `OrchardTestHost`s can share a data folder and a tenant is likely, since web farms do so, and is not proven.
- Stripe's rules on idempotency keys, late search results, test clocks, event order and repeats come from search results that quote Stripe's pages, because this environment could not open the site. To confirm against Stripe's API reference ("Idempotent requests", "Search", "Test clocks") and webhook guide before 09-P3-1.
- That status checks don't run in GitHub's temporary private forks comes from search results that quote GitHub's documentation on collaborating in a temporary private fork; to confirm there before 09-P0-1 is merged.
- Return reasons, time limits and the limit on presenting a debit again are to be confirmed against the current Nacha Operating Rules before 09-P3-6. Only secondary summaries were found.
- Time per scenario, runs per night and the size of the pull request subset are unknown until 09-P0-2 measures them. The 15 minutes in A14 is a limit we set, not an estimate.
- That Stripe.net checks a notice's age against the computer's clock, which answers it retries and how long it waits were read from its v53.3.0 source.
- One CI run was used for the job times in 5.9. Several runs should be averaged when 09-P7-1 starts.
- CsCheck's licence was read from its NuGet listing (Apache-2.0).
