using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Checkout",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Name = "Checkout",
    Id = CheckoutConstants.Features.Area,
    Description = "Provides a provider-agnostic checkout and payment framework reusable by subscriptions and one-time purchases.",
    Category = "Commerce",
    Dependencies =
    [
        CommerceConstants.Features.Area,
        OrchardCoreFeatureIds.Jobs,

        // The crestapps-browser helpers that press Apply when the shopper presses Enter in the box of a code.
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "Payment Rate Limits",
    Id = CheckoutConstants.Features.RateLimits,
    Description = "Limits how often the payment, payment status, checkout start and discount code routes can be called, as built-in group limits of Orchard Core's Rate Limits (listed under Tools > Rate Limits), and answers a refused call with a JSON body and a Retry-After header. Enable it on every store; the card-testing protection works without it.",
    Category = "Commerce",
    Dependencies =
    [
        CheckoutConstants.Features.Area,
        OrchardCoreFeatureIds.RateLimits,
    ]
)]

[assembly: Feature(
    Name = "Test payments",
    Id = CheckoutConstants.Features.TestProvider,
    Description = "Adds a test payment method that confirms every checkout payment without moving money, for development and automated tests. It is active only in the Development environment unless configuration allows it.",
    Category = "Payment Providers",
    Dependencies =
    [
        CheckoutConstants.Features.Area,
        OrchardCoreFeatureIds.Jobs,
    ]
)]

[assembly: Feature(
    Name = "Checkout API",
    Id = CheckoutConstants.Features.Api,
    Description = "Lets a headless storefront or app read a checkout, put codes on it, pay it with a provider's client SDK and complete it over the commerce JSON API. A guest's checkout travels in the X-Checkout-Token header. Enable OpenAPI to document it.",
    Category = "Commerce",
    Dependencies =
    [
        CheckoutConstants.Features.Area,
    ]
)]
