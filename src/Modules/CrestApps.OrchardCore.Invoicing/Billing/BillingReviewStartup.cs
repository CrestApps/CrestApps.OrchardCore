using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Recipes;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Deployment;
using OrchardCore.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Registers billing review (plan M17) with the Billing feature: the review and posting service, the review queue and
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
        services.TryAddScoped<IBillingPostingRuleAuthorizer, BillingPostingRuleAuthorizer>();

        // Charges entered by hand are always a source; the modules that make billable items add theirs.
        services.AddBillableItemSource(
            BillingReviewQuery.ManualSource,
            LocalizationSource.Create<BillingReviewStartup>("Entered by hand"),
            LocalizationSource.Create<BillingReviewStartup>("Charges entered by hand"));
    }
}

/// <summary>
/// Lets an account choose how its work is grouped into invoices, when the Accounts feature is on.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(AccountsConstants.Feature)]
public sealed class BillingReviewAccountsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, AccountInvoiceGroupingDisplayDriver>();
        services.AddPartyBillingProfileSource<AccountInvoiceGroupingProfileSource>();
    }
}

/// <summary>
/// Adds Commerce &gt; Billing Review and Commerce &gt; Billing Posting Rules.
/// </summary>
public sealed class BillingReviewAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public BillingReviewAdminMenu(IStringLocalizer<BillingReviewAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Commerce"], commerce => commerce
                .Add(S["Billing review"], S["Billing review"].PrefixPosition("4.5"), review => review
                    .Id("billingReview")
                    .Action("Index", "BillingReview", new RouteValueDictionary { { "area", InvoicingConstants.Features.Area } })
                    .Permission(InvoicingPermissions.ReviewAccountBilling)
                    .LocalNav())
                .Add(S["Billing posting rules"], S["Billing posting rules"].PrefixPosition("4.55"), rules => rules
                    .Id("billingPostingRules")
                    .Action("Index", "BillingPostingRules", new RouteValueDictionary { { "area", InvoicingConstants.Features.Area } })
                    .Permission(InvoicingPermissions.ReviewBilling)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Imports the billing posting rules with a recipe step.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class BillingReviewRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<BillingPostingRulesRecipeStep>();
}

/// <summary>
/// Exports the billing posting rules with a deployment step.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class BillingReviewDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<BillingPostingRulesDeploymentSource, BillingPostingRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<BillingPostingRulesDeploymentStep>>();
}

/// <summary>
/// Describes the billing review settings and the billing posting rules recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class BillingReviewRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, BillingPostingRulesRecipeStepSchema>();
        services.AddDeploymentStepSchema<BillingPostingRulesDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, BillingReviewSettingsSchema>();
    }
}

/// <summary>
/// Starts workflows from billing review and gives workflows its tasks, when Workflows is on.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class BillingReviewWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IBillingReviewObserver, BillingReviewWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BillingPostingRule>, BillingPostingRuleWorkflowHandler>());

        services.AddActivity<BillableItemsReviewedEvent, InvoiceEventDisplayDriver<BillableItemsReviewedEvent>>();
        services.AddActivity<BillingPostedEvent, InvoiceEventDisplayDriver<BillingPostedEvent>>();
        services.AddActivity<BillingPostingRuleChangedEvent, InvoiceEventDisplayDriver<BillingPostingRuleChangedEvent>>();
        services.AddActivity<ApproveBillableItemsTask, BillingReviewTaskDisplayDriver<ApproveBillableItemsTask>>();
        services.AddActivity<MarkBillableItemsNonBillableTask, BillingReviewTaskDisplayDriver<MarkBillableItemsNonBillableTask>>();
        services.AddActivity<DeferBillableItemsTask, BillingReviewTaskDisplayDriver<DeferBillableItemsTask>>();
        services.AddActivity<PostBillingTask, BillingReviewTaskDisplayDriver<PostBillingTask>>();
    }
}

/// <summary>
/// Describes the billing review workflow activities to CrestApps Recipes.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class BillingReviewWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<BillableItemsReviewedEventSchema>()
            .AddWorkflowActivitySchema<BillingPostedEventSchema>()
            .AddWorkflowActivitySchema<BillingPostingRuleChangedEventSchema>()
            .AddWorkflowActivitySchema<ApproveBillableItemsTaskSchema>()
            .AddWorkflowActivitySchema<MarkBillableItemsNonBillableTaskSchema>()
            .AddWorkflowActivitySchema<DeferBillableItemsTaskSchema>()
            .AddWorkflowActivitySchema<PostBillingTaskSchema>();
    }
}
