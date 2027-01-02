using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Drivers;
using CrestApps.OrchardCore.Subscriptions.Filters;
using CrestApps.OrchardCore.Subscriptions.Handlers;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Registers the terms the people who buy a site accept: at checkout, at their first sign-in and when a text changes.
/// </summary>
[Feature(SubscriptionConstants.Features.SiteTerms)]
public sealed class SiteTermsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<SoldSiteTerms>();
        services.AddScoped(provider => new Lazy<SoldSiteTerms>(provider.GetRequiredService<SoldSiteTerms>));
        services.AddScoped<SiteTermsForm>();

        services.AddDisplayDriver<WaiverDocument, SiteTermsDocumentDisplayDriver>();
        services.AddDisplayDriver<CheckoutFlow, SiteTermsStepDisplayDriver>();
        services.AddScoped<ICheckoutPaymentGate, SiteTermsPaymentGate>();
        services.AddScoped<ICheckoutHandler, SiteTermsCheckoutHandler>();
        services.AddScoped<IContentHandler, SiteTermsPublishHandler>();

        services.AddScoped<IUserClaimsProvider, SiteTermsClaimsProvider>();
        services.Configure<MvcOptions>(options => options.Filters.Add<SiteTermsFilter>());
    }
}
