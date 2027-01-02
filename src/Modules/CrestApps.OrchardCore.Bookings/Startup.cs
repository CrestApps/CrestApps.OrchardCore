using CrestApps.OrchardCore.Bookings.Deployments;
using CrestApps.OrchardCore.Bookings.Drivers;
using CrestApps.OrchardCore.Bookings.Handlers;
using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Jobs;
using CrestApps.OrchardCore.Bookings.Migrations;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Navigation;
using CrestApps.OrchardCore.Bookings.Recipes;
using CrestApps.OrchardCore.Bookings.Recipes.Workflows;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Bookings;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Dates, bookings and balances live in their own YesSql collection, which has to be declared to be stored.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(BookingsConstants.CollectionName));
        services.AddDataMigration<BookingMigrations>()
            .AddIndexProvider<BookingSlotIndexProvider>()
            .AddIndexProvider<BookingIndexProvider>()
            .AddIndexProvider<BookingBalanceIndexProvider>()
            .AddIndexProvider<BookingWaitlistEntryIndexProvider>()
            .AddIndexProvider<BookingAttendeeIndexProvider>();
        services.AddScoped<IBookingSlotStore, BookingSlotStore>();
        services.AddScoped<IBookingStore, BookingStore>();
        services.AddScoped<IBookingBalanceStore, BookingBalanceStore>();
        services.AddScoped<IBookingWaitlistStore, BookingWaitlistStore>();
        services.AddAttemptPolicy(BookingsConstants.WaitlistJoinAttemptPolicy, 60, TimeSpan.FromHours(1))
            .AddSharedNetworkAttemptPolicy(BookingsConstants.WaitlistJoinProxyAttemptPolicy, BookingsConstants.WaitlistJoinAttemptPolicy, 300, TimeSpan.FromHours(1));

        // A full departure's waitlist: offers e-mailed with a signed link that books the places kept for the person.
        services.AddScoped<BookingWaitlistService>();
        services.AddScoped<IBookingWaitlistHandler, BookingWaitlistEmailHandler>();
        services.AddSignedLinks();

        // Who each person of a booking is: a party of any kind, picked by the store or chosen by a signed-in buyer.
        services.AddPartyDirectory();
        services.AddScoped<BookingAttendeeChoices>();
        services.AddPersonalDataContributor<BookingPersonalDataContributor>();
        services.AddScoped<BookingCapacityService>();
        services.AddScoped<BookingPricing>();

        // Prices, refunds and percentages are posted from number inputs, which write a dot in every language.
        services.AddInvariantNumberInputs();
        services.AddScoped<BookingService>();
        services.AddScoped<BookingEmailSender>();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(BookingEmailSender.EmailKind, LocalizationSource.Create<Startup>("Booking confirmed or canceled"));
        services.AddScoped<BookingDepositService>();
        services.AddScoped<BookingBalanceCharger>();
        services.AddScoped<ITransactionEventHandler, BookingBalanceChargeHandler>();
        services.AddScoped<BookingDates>();
        services.AddScoped<ITransactionPaymentHandler, BookingBalancePaymentHandler>();

        // A booking's date and option ride on its cart line, and its order line books it.
        services.AddScoped<ICartLineHandler, BookingCartLineHandler>();
        services.AddScoped<IOrderEventHandler, BookingOrderEventHandler>();
        services.AddScoped<ICartActionProvider, BookingCartActionProvider>();
        services.Configure<CartOptions>(options => options.ChooseOnProductPageParts.Add(nameof(BookingPart)));

        // A deposit now, and the rest owed and charged to the same card later.
        services.AddScoped<ICheckoutTenderProvider, BookingBalanceTenderProvider>();

        // Before a payment starts, a booking whose hold ran out takes its dates again, or the payment is refused.
        services.AddScoped<ICheckoutPaymentGate, BookingHoldPaymentGate>();
        services.AddDisplayDriver<CheckoutFlow, BookingDepositCheckoutFlowDisplayDriver>();
        services.AddDisplayDriver<CheckoutFlow, BookingTravelersCheckoutFlowDisplayDriver>();

        services.AddContentPart<BookingPart>()
            .UseDisplayDriver<BookingPartDisplayDriver>();
        services.AddDisplayDriver<Booking, BookingDisplayDriver>();
        services.AddDisplayDriver<BookingWaitlistEntry, BookingWaitlistEntryDisplayDriver>();

        services.AddJob<BookingsJob>(BookingsJob.Name, BookingsJob.Describe)
            .ReplaceBackgroundTask(BookingsJob.Name, "CrestApps.OrchardCore.Bookings.BackgroundTasks.BookingsBackgroundTask");
        services.AddPermissionProvider<BookingsPermissionProvider>();
        services.AddNavigationProvider<BookingsAdminMenu>();

        // The upcoming open dates are exported in the shape the BookingDates recipe step reads.
        services.AddDeployment<BookingDatesDeploymentSource, BookingDatesDeploymentStep, SummaryDeploymentStepDisplayDriver<BookingDatesDeploymentStep>>();
    }
}

/// <summary>
/// Adds dates to booking products from a recipe, such as a sample tour's departures.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<BookingDatesStep>();
    }
}

/// <summary>
/// Describes the BookingDates recipe and deployment steps and the booking part to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, BookingDatesRecipeStepSchema>();
        services.AddDeploymentStepSchema<BookingDatesDeploymentStepSchema>();
        services.AddScoped<IContentSchemaDefinition, BookingPartSchemaDefinition>();
    }
}

/// <summary>
/// Describes the booking workflow events to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<BookingCreatedEventSchema>()
            .AddWorkflowActivitySchema<BookingConfirmedEventSchema>()
            .AddWorkflowActivitySchema<BookingRescheduledEventSchema>()
            .AddWorkflowActivitySchema<BookingCanceledEventSchema>()
            .AddWorkflowActivitySchema<BookingCompletedEventSchema>()
            .AddWorkflowActivitySchema<BookingNoShowEventSchema>()
            .AddWorkflowActivitySchema<BookingExpiredEventSchema>()
            .AddWorkflowActivitySchema<BookingPaymentReceivedEventSchema>()
            .AddWorkflowActivitySchema<BookingPaymentFailedEventSchema>()
            .AddWorkflowActivitySchema<BookingRefundedEventSchema>();
    }
}
