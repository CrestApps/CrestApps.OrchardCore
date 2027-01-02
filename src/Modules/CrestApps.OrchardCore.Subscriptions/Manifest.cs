using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Receipts.Core;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Waivers;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Subscriptions",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Name = "Subscriptions",
    Id = SubscriptionConstants.Features.Area,
    Description = "Sells recurring plans through the checkout and keeps a durable agreement for every subscriber.",
    Category = "Subscriptions",
    Dependencies =
    [
        OrchardCoreFeatureIds.Contents,
        OrchardCoreFeatureIds.ContentTypes,
        OrchardCoreFeatureIds.Title,
        UsersConstants.Feature.Area,
        ProductConstants.Feature.ModuleId,

        // Subscriptions never collects money itself. Checkout is a hard dependency because it owns the
        // only path that takes a payment and the only ledger that records one.
        CheckoutConstants.Features.Area,
        ReceiptsConstants.Feature.Area,

        // The account pages ask before canceling a subscription with the shared browser helpers.
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "Subscriptions - Sites",
    Id = SubscriptionConstants.Features.Tenants,
    Description = "Sells Orchard Core sites through the public checkout, creating each one from a durable job that survives a restart and retries on failure. Works in the Default tenant, and in a parent tenant, whose sites are its child tenants.",
    Category = "Subscriptions",
    Dependencies =
    [
        SubscriptionConstants.Features.Area,
    ]
)]

[assembly: Feature(
    Name = "Subscriptions - Site Terms",
    Id = SubscriptionConstants.Features.SiteTerms,
    Description = "Has the people who buy a site accept your terms, privacy notice and data processing terms at checkout, keeps the evidence, asks them again when a text changes, and refuses live payments until the texts are approved.",
    Category = "Subscriptions",
    Dependencies =
    [
        SubscriptionConstants.Features.Tenants,

        // The texts are documents with versions, and an acceptance is a signature of one.
        WaiversConstants.Features.Waivers,
    ]
)]

[assembly: Feature(
    Name = "Subscriptions - Installment Plans",
    Id = SubscriptionConstants.Features.Installments,
    Description = "Lets a balance be paid in installments: an administrator sets up a payment plan for a customer, another module creates one for its own record, or the customer chooses installments when paying an outstanding balance at checkout. The card used for the first payment is saved and charged for the rest, or the payments are invoiced, with reminders and receipts.",
    Category = "Subscriptions",
    Dependencies =
    [
        // Installment plans don't sell products or subscription plans, so they don't need the Subscriptions feature
        // or Products: a club can let families pay a season fee in installments without either.

        // Every payment on a plan is a ledger transaction, so the customer sees and pays them like any other.
        TransactionsConstants.Features.Area,
        CheckoutConstants.Features.Area,

        // A plan belongs to a customer account, and a new customer can be created with the plan.
        OrchardCoreFeatureIds.Users,
    ]
)]
