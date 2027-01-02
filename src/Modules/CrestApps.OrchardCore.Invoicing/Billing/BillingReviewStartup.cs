using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Registers billing review with the Billing feature: the review and posting service, the review queue and
/// its rows, the posting rules with their page and hourly task, and the billing review settings.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
public sealed class BillingReviewStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddInvoicingBillingReview()
            .AddRecordDirectory()
            .AddIndexProvider<BillingPostingRuleIndexProvider>()
            .AddDisplayDriver<BillingReviewRow, BillingReviewRowDisplayDriver>()
            .AddDisplayDriver<BillingPostingRule, BillingPostingRuleDisplayDriver>()
            .AddSiteDisplayDriver<BillingReviewSettingsDisplayDriver>()
            .AddNavigationProvider<BillingReviewAdminMenu>();

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BillingPostingRule>, BillingPostingRuleHandler>());
        services.AddSingleton<IBackgroundTask, BillingPostingRulesBackgroundTask>();
        services.TryAddScoped<IBillingReviewAccessService, BillingReviewAccessService>();
        services.AddUserPrincipals();
        services.AddScoped<BillingReviewFilters>();
        services.TryAddScoped<IBillingPostingRuleAuthorizer, BillingPostingRuleAuthorizer>();

        // Charges entered by hand are always a source; the modules that make billable items add theirs.
        services.AddBillableItemSource(
            BillingReviewQuery.ManualSource,
            LocalizationSource.Create<BillingReviewStartup>("Entered by hand"),
            LocalizationSource.Create<BillingReviewStartup>("Charges entered by hand"));
    }
}
