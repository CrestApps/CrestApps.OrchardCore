using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Customers.BackgroundTasks;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Core.Indexes;
using CrestApps.OrchardCore.Customers.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Drivers;
using CrestApps.OrchardCore.Customers.Handlers;
using CrestApps.OrchardCore.Customers.Migrations;
using CrestApps.OrchardCore.Customers.Navigation;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Customers.Recipes;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Customers.ViewModels;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Commerce.Webhooks;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Customers.Api;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Users.Events;
using OrchardCore.Users.Handlers;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Customers;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        // Customers live in their own YesSql collection, which has to be declared for its documents to be stored.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(CustomersConstants.CollectionName));
        services.AddDataMigration<CustomerMigrations>()
            .AddIndexProvider<CustomerIndexProvider>();

        services.AddScoped<ICustomerStore, CustomerStore>();

        // A customer's consent to marketing, which every campaign asks and a campaign's unsubscribe link withdraws.
        services.AddConsentSource<CustomerMarketingConsentSource>();
        services.AddScoped<ICustomerService, DefaultCustomerService>();

        // Customers are parties: pickers and lists in any module find and name them by their customer record id.
        services.AddPartySource<CustomerPartySource>(PartyKinds.Customer, LocalizationSource.Create<Startup>("Customer"), CustomerPermissions.ViewCustomers);

        // A customer is billed from their record: contact, default addresses, tax id and exemption. The user the record
        // belongs to acts for it.
        services.AddPartyBillingProfileSource<CustomerBillingProfileSource>();
        services.AddPartyMemberSource<CustomerPartyMemberSource>();

        // A customer party's tax profile gets the customer record's type, exemption and certificates, by the rules
        // checkout tax uses. The profile service itself comes with Taxation, or with the feature that taxes a document.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPartyTaxProfileProvider, CustomerPartyTaxProfileProvider>());

        // A guest's history joins their account once the account's email is verified. Following a confirmation link is
        // one proof of the address, recorded by the Users building block's handler, which is registered first so the
        // merge on ConfirmedAsync sees it; and a link only confirms the address it was sent to.
        services.AddEmailOwnershipConfirmation();
        services.AddScoped<ICustomerMergeService, DefaultCustomerMergeService>();
        services.AddScoped<ILoginFormEvent, CustomerMergeLoginFormEvent>();
        services.AddScoped<IRegistrationFormEvents, CustomerMergeRegistrationFormEvent>();
        services.AddScoped<IUserEventHandler, CustomerMergeUserEventHandler>();

        // The guest-order claim link: offered on the orders page to a user whose address isn't proved, e-mailed to the
        // address, and limited per user and per network so it can't flood a mailbox.
        services.AddSignedLinks();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(
                GuestOrderClaimConstants.EmailKind,
                LocalizationSource.Create<Startup>("Guest orders claim link"),
                LocalizationSource.Create<Startup>("{{ Url }}: the link that adds the orders placed as a guest to the account."));
        services.AddAttemptPolicy(GuestOrderClaimConstants.NetworkAttemptPolicy, 10, TimeSpan.FromMinutes(10))
            .AddAttemptPolicy(GuestOrderClaimConstants.UserAttemptPolicy, 3, TimeSpan.FromHours(1));
        services.AddScoped<GuestOrderClaims>();
        services.AddShapeTableProvider<GuestOrderClaimShapeTableProvider>();

        services.AddScoped<CustomerAddressBook>();

        // Checkout steps such as Shipping list and save the buyer's addresses through the Addresses contract.
        services.AddScoped<IShippingAddressBook, CustomerShippingAddressBook>();
        services.AddScoped<CustomerAccountPages>();

        // Sample stores add their customers through a recipe. Customers are personal data: the deployment step exports
        // them only when an administrator adds it to a plan, and leaves out the customers who have a user account.
        services.AddRecipeExecutionStep<CustomersStep>();
        services.AddDeployment<CustomersDeploymentSource, CustomersDeploymentStep, SummaryDeploymentStepDisplayDriver<CustomersDeploymentStep>>();
        services.AddDeploymentStepSchema<CustomersDeploymentStepSchema>();

        // Access and erasure requests, and the retention windows for guests' personal data.
        services.AddScoped<ICustomerPrivacyService, DefaultCustomerPrivacyService>();

        // Erasing or exporting a customer covers what every other module keeps about them, through each module's
        // personal-data contributor: commerce records, the CRM, Workforce, Scheduling, Bookings and the rest.
        services.AddPersonalData();
        services.AddScoped<ICustomerPrivacyHandler, PersonalDataCustomerPrivacyHandler>();
        services.AddSingleton<IBackgroundTask, CustomerRetentionBackgroundTask>();
        services.AddSiteDisplayDriver<CustomerPrivacySettingsDisplayDriver>();
        services.AddNavigationProvider<CustomerSettingsAdminMenu>();

        // Lets a role that holds only the manage customers permission open Settings > Commerce > Customers.
        // The group is registered here, not with the checkout setting, because the privacy settings share it.
        services.AddSiteSettingsPermission(CustomersConstants.SettingsGroupId, CustomerPermissions.ManageCustomers);

        // Statements, receipts and reminders address a customer by their customer record once there is one.
        services.AddScoped<DefaultCustomerContactResolver>();
        services.Replace(ServiceDescriptor.Scoped<ICustomerContactResolver, CustomerRecordContactResolver>());

        services.AddPermissionProvider<CustomerPermissionsProvider>();
        services.AddNavigationProvider<CustomersAdminMenu>();
        services.AddNavigationProvider<CustomersAccountMenu>();
        services.AddDisplayDriver<Customer, CustomerDisplayDriver>();
        services.AddDisplayDriver<CustomerEditViewModel, CustomerEditDisplayDriver>();
        services.AddDisplayDriver<CustomerAddressViewModel, CustomerAddressEditDisplayDriver>();
        services.AddDisplayDriver<MyAccountViewModel, MyAccountEditDisplayDriver>();
    }
}

/// <summary>
/// The Contact step of an order's checkout, and its setting, when Orders is enabled.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders)]
public sealed class OrdersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ICheckoutHandler, CustomerContactCheckoutHandler>();

        // Who is buying, a business or a person, and whether they are exempt, reaches checkout tax.
        services.AddScoped<ICheckoutTaxProfileHandler, CustomerCheckoutTaxProfileHandler>();
        services.AddScoped<CustomerContactStepService>();
        services.AddScoped<ICheckoutContactStep, CustomerCheckoutContactStep>();
        services.AddDisplayDriver<CheckoutFlow, CustomerContactCheckoutFlowDisplayDriver>();
        services.AddSiteDisplayDriver<CustomerCheckoutSettingsDisplayDriver>();
    }
}

/// <summary>
/// The store's own checkout fields: the Checkout details content type, its editor on the Contact step, and what was
/// entered on the order's pages.
/// </summary>
[Feature(CustomersConstants.Features.CheckoutDetails)]
public sealed class CheckoutDetailsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<CheckoutDetailsMigrations>();
        services.AddScoped<CheckoutDetailsForm>();
        services.AddScoped<ICheckoutHandler, CheckoutDetailsCheckoutHandler>();
        services.AddDisplayDriver<CheckoutFlow, CheckoutDetailsCheckoutFlowDisplayDriver>();
        services.AddDisplayDriver<Order, OrderCheckoutDetailsDisplayDriver>();
    }
}

/// <summary>
/// Store credit: given to customers by hand or as a refund, and paying toward their checkouts after tax.
/// </summary>
[Feature(CustomersConstants.Features.StoreCredit)]
public sealed class StoreCreditStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<StoreCreditMigrations>()
            .AddIndexProvider<Indexes.StoreCreditAccountIndexProvider>();
        services.AddScoped<IStoreCreditStore, StoreCreditStore>();
        services.AddScoped<StoreCreditService>();
        services.AddScoped<ICustomerCreditService, StoreCreditCustomerCreditService>();
        services.AddScoped<ICommercePersonalDataContributor, StoreCreditPersonalDataContributor>();
        services.AddScoped<StoreCreditTenderProvider>();
        services.AddScoped<ICheckoutTenderProvider>(serviceProvider => serviceProvider.GetRequiredService<StoreCreditTenderProvider>());
        services.AddScoped<Orders.Core.Services.IOrderStoreCreditRefunder>(serviceProvider => serviceProvider.GetRequiredService<StoreCreditTenderProvider>());
        services.AddDisplayDriver<CheckoutFlow, StoreCreditCheckoutFlowDisplayDriver>();
        services.AddDisplayDriver<Customer, CustomerStoreCreditDisplayDriver>();
        services.AddNavigationProvider<StoreCreditAccountMenu>();
        services.AddRecipeExecutionStep<StoreCreditAccountsStep>();
        services.AddScoped<IRecipeStep, StoreCreditAccountsRecipeStepSchema>();
        services.AddDeployment<StoreCreditAccountsDeploymentSource, StoreCreditAccountsDeploymentStep, SummaryDeploymentStepDisplayDriver<StoreCreditAccountsDeploymentStep>>();
        services.AddDeploymentStepSchema<StoreCreditAccountsDeploymentStepSchema>();
    }
}

/// <summary>
/// Loyalty points: earned on orders, taken back on cancels and refunds, and spent toward checkouts after tax.
/// </summary>
[Feature(CustomersConstants.Features.Loyalty)]
public sealed class LoyaltyStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<LoyaltyMigrations>()
            .AddIndexProvider<Indexes.LoyaltyAccountIndexProvider>();
        services.AddScoped<ILoyaltyStore, LoyaltyStore>();
        services.AddScoped<LoyaltyService>();
        services.AddScoped<LoyaltyTenderProvider>();
        services.AddScoped<ICheckoutTenderProvider>(serviceProvider => serviceProvider.GetRequiredService<LoyaltyTenderProvider>());
        services.AddScoped<LoyaltyOrderEventHandler>();
        services.AddScoped<Orders.Core.Services.IOrderEventHandler>(serviceProvider => serviceProvider.GetRequiredService<LoyaltyOrderEventHandler>());
        services.AddDisplayDriver<CheckoutFlow, LoyaltyCheckoutFlowDisplayDriver>();
        services.AddDisplayDriver<Customer, CustomerLoyaltyDisplayDriver>();
        services.AddSiteDisplayDriver<LoyaltySettingsDisplayDriver>();
        services.AddSiteSettingsPermission(CustomersConstants.LoyaltySettingsGroupId, CustomerPermissions.ManageCustomers);
        services.AddNavigationProvider<LoyaltyAccountMenu>();
        services.AddNavigationProvider<LoyaltySettingsAdminMenu>();
        services.AddRecipeExecutionStep<LoyaltyAccountsStep>();
        services.AddScoped<IRecipeStep, LoyaltyAccountsRecipeStepSchema>();
        services.AddDeployment<LoyaltyAccountsDeploymentSource, LoyaltyAccountsDeploymentStep, SummaryDeploymentStepDisplayDriver<LoyaltyAccountsDeploymentStep>>();
        services.AddDeploymentStepSchema<LoyaltyAccountsDeploymentStepSchema>();
    }
}

/// <summary>
/// Referrals: a link per customer, a discount for the friend, and a reward for the customer on the friend's first order.
/// </summary>
[Feature(CustomersConstants.Features.Referrals)]
public sealed class ReferralsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Referral codes generated per network.
        services.AddAttemptPolicy(Controllers.ReferralController.ReferralAttemptPolicy, 20, TimeSpan.FromHours(1));

        services.AddDataMigration<ReferralMigrations>()
            .AddIndexProvider<Indexes.ReferralProfileIndexProvider>();
        services.AddScoped<IReferralStore, ReferralStore>();
        services.AddScoped<ReferralService>();
        services.AddScoped<ICheckoutHandler, ReferralCheckoutHandler>();
        services.AddScoped<ReferralOrderEventHandler>();
        services.AddScoped<Orders.Core.Services.IOrderEventHandler>(serviceProvider => serviceProvider.GetRequiredService<ReferralOrderEventHandler>());
        services.AddSiteDisplayDriver<ReferralSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(CustomersConstants.ReferralSettingsGroupId, CustomerPermissions.ManageCustomers);
        services.AddNavigationProvider<ReferralAccountMenu>();
        services.AddNavigationProvider<ReferralSettingsAdminMenu>();
        services.AddRecipeExecutionStep<ReferralProfilesStep>();
        services.AddScoped<IRecipeStep, ReferralProfilesRecipeStepSchema>();
        services.AddDeployment<ReferralProfilesDeploymentSource, ReferralProfilesDeploymentStep, SummaryDeploymentStepDisplayDriver<ReferralProfilesDeploymentStep>>();
        services.AddDeploymentStepSchema<ReferralProfilesDeploymentStepSchema>();
    }
}

[Feature(CustomersConstants.Features.Api)]
[RequireFeatures(OrderConstants.Features.Orders, CheckoutConstants.Features.Api)]
public sealed class CheckoutApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapCustomerCheckoutApi();
}

[Feature(CustomersConstants.Features.Api)]
[RequireFeatures(CustomersConstants.Features.StoreCredit, CheckoutConstants.Features.Api)]
public sealed class StoreCreditApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapStoreCreditCheckoutApi();
}

[Feature(CustomersConstants.Features.Api)]
[RequireFeatures(CustomersConstants.Features.Loyalty, CheckoutConstants.Features.Api)]
public sealed class LoyaltyApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapLoyaltyCheckoutApi();
}

[Feature(CustomersConstants.Features.Api)]
public sealed class AccountApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapCustomerAccountApi();
        routes.MapCustomerAdminApi();
    }
}

/// <summary>
/// Tells webhooks about new customers when the Commerce Webhooks feature is on.
/// </summary>
[RequireFeatures(CommerceConstants.Features.Webhooks)]
public sealed class WebhooksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ICustomerHandler, CustomerWebhookHandler>();
        services.AddWebhookEvent(CommerceWebhookEvents.CustomerCreated, "Customer created", "Customers");
    }
}

/// <summary>
/// The built-in limit of the guest-order claim link's posts, listed read-only under Tools &gt; Rate Limits. The attempt
/// policies of <see cref="GuestOrderClaims"/> limit the links each user asks for on top of it.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class GuestOrderClaimRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(GuestOrderClaimConstants.RateLimitGroup, 20, TimeSpan.FromMinutes(10)));
}
