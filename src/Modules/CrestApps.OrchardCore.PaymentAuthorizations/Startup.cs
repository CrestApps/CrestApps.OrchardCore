using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.PaymentAuthorizations.Deployments;
using CrestApps.OrchardCore.PaymentAuthorizations.Drivers;
using CrestApps.OrchardCore.PaymentAuthorizations.Migrations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Navigation;
using CrestApps.OrchardCore.PaymentAuthorizations.Recipes;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;
using CrestApps.OrchardCore.PaymentAuthorizations.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.PaymentAuthorizations;

/// <summary>
/// The Payment Authorizations feature: the store, the payer's pages, the admin pages, the settings, the e-mailed copies
/// and the background jobs.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // A request posts an amount, which binds the same in every culture.
        services.AddInvariantNumberInputs();

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(PaymentAuthorizationsConstants.CollectionName));
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(PaymentAuthorizationWork.CollectionName));
        services.AddPaymentAuthorizationsCore();
        services.AddIndexProvider<PaymentAuthorizationIndexProvider>();
        services.AddIndexProvider<PaymentAuthorizationUseIndexProvider>();
        services.AddIndexProvider<PaymentAuthorizationAuditIndexProvider>();
        services.AddDataMigration<PaymentAuthorizationsMigrations>();
        services.AddRecordSource<PaymentAuthorizationRecordSource>();
        services.AddAttachmentAccessProvider<PaymentAuthorizationAttachmentAccessProvider>();
        services.AddSignatureOwnerProvider<PaymentAuthorizationSignatureOwnerProvider>();
        services.AddJob<PaymentAuthorizationFollowUpJob>(PaymentAuthorizationFollowUpJob.Name, PaymentAuthorizationFollowUpJob.Describe)
            .ReplaceBackgroundTask(PaymentAuthorizationFollowUpJob.Name, "CrestApps.OrchardCore.PaymentAuthorizations.Services.PaymentAuthorizationFollowUpBackgroundTask");
        services.AddJob<PaymentAuthorizationMaintenanceJob>(PaymentAuthorizationMaintenanceJob.Name, PaymentAuthorizationMaintenanceJob.Describe)
            .ReplaceBackgroundTask(PaymentAuthorizationMaintenanceJob.Name, "CrestApps.OrchardCore.PaymentAuthorizations.Services.PaymentAuthorizationMaintenanceBackgroundTask");

        services.AddScoped<PaymentAuthorizationRows>();
        services.AddPermissionProvider<PaymentAuthorizationsPermissionProvider>();
        services.AddNavigationProvider<PaymentAuthorizationsAdminMenu>();
        services.AddNavigationProvider<PaymentAuthorizationsAccountMenu>();
        services.AddDisplayDriver<PaymentAuthorization, PaymentAuthorizationDisplayDriver>();
        services.AddDisplayDriver<RequestPaymentAuthorizationViewModel, RequestPaymentAuthorizationDisplayDriver>();
        services.AddDisplayDriver<UserMenu, PaymentAuthorizationsUserMenuDisplayDriver>();
        services.AddSiteDisplayDriver<PaymentAuthorizationSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PaymentAuthorizationsConstants.SettingsGroupId, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations);

        services.AddScoped<PaymentAuthorizationRecipients>();
        services.AddPaymentAuthorizationObserver<PaymentAuthorizationCopyObserver>();
        services.AddTemplatedEmails();
        services.AddTemplatedEmailKind(
            PaymentAuthorizationsConstants.EmailGroup,
            PaymentAuthorizationsConstants.EmailKinds.Copy,
            LocalizationSource.Create<Startup>("Copy of an authorization, sent to the person who signed it"),
            LocalizationSource.Create<Startup>("{{ Values.Text }} (the text that was signed), {{ Values.PayerName }}, {{ Values.SignerName }}, {{ Values.Method }} and {{ Values.Url }} (the payer's page, empty for someone who can't open it)"));
        services.AddTemplatedEmailKind(
            PaymentAuthorizationsConstants.EmailGroup,
            PaymentAuthorizationsConstants.EmailKinds.PayerCopy,
            LocalizationSource.Create<Startup>("Copy of an authorization, sent to the payer's billing contact and the people who manage its billing when someone else signed it"),
            LocalizationSource.Create<Startup>("{{ Values.Text }} (the text that was signed), {{ Values.PayerName }}, {{ Values.SignerName }}, {{ Values.Method }} and {{ Values.Url }} (the payer's page, empty for someone who can't open it)"));
        services.AddTemplatedEmailKind(
            PaymentAuthorizationsConstants.EmailGroup,
            PaymentAuthorizationsConstants.EmailKinds.Revoked,
            LocalizationSource.Create<Startup>("Confirmation that an authorization was revoked"),
            LocalizationSource.Create<Startup>("{{ Values.PayerName }}, {{ Values.SignerName }}, {{ Values.Method }} and {{ Values.Url }} (the payer's page, empty for someone who can't open it)"));
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        MapPayerRoute(routes, PaymentAuthorizationsConstants.RouteNames.MyAuthorizations, "payment-authorizations", "Index");
        MapPayerRoute(routes, PaymentAuthorizationsConstants.RouteNames.MyAuthorization, "payment-authorizations/{id}", "Details");
        MapPayerRoute(routes, "MyPaymentAuthorizationReview", "payment-authorizations/{id}/review", "Review");
        MapPayerRoute(routes, "MyPaymentAuthorizationRevoke", "payment-authorizations/{id}/revoke", "Revoke");
        MapPayerRoute(routes, "MyPaymentAuthorizationSignedCopy", "payment-authorizations/{id}/signed-copy", "SignedCopy");
    }

    private static void MapPayerRoute(IEndpointRouteBuilder routes, string name, string pattern, string action)
        => routes.MapAreaControllerRoute(
            name: name,
            areaName: PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
            pattern: pattern,
            defaults: new { controller = "MyPaymentAuthorizations", action });
}

/// <summary>
/// With Notifications on, someone who has an account is also notified of their copy, the way they chose.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IPaymentAuthorizationUserNotifier, PaymentAuthorizationUserNotifier>();
        services.AddNotificationType(
            PaymentAuthorizationsConstants.NotificationTypes.Changed,
            LocalizationSource.Create<NotificationsStartup>("Payment authorizations"),
            type => type.Description = LocalizationSource.Create<NotificationsStartup>("Your copy of a payment authorization you signed or that someone signed for an account you manage the billing of, and when one you signed is revoked."));
    }
}

/// <summary>
/// Adds the payment authorization workflow events.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPaymentAuthorizationObserver<PaymentAuthorizationWorkflowObserver>();
        services.AddActivity<PaymentAuthorizationGrantedEvent, PaymentAuthorizationGrantedEventDisplayDriver>();
        services.AddActivity<PaymentAuthorizationRevokedEvent, PaymentAuthorizationRevokedEventDisplayDriver>();
    }
}

/// <summary>
/// Describes the payment authorization workflow events to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<PaymentAuthorizationGrantedEventSchema>()
            .AddWorkflowActivitySchema<PaymentAuthorizationRevokedEventSchema>();
    }
}

/// <summary>
/// Adds the <c>PaymentAuthorizationSettings</c> recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<PaymentAuthorizationSettingsStep>();
    }
}

/// <summary>
/// Adds the deployment step that exports the texts and settings.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<PaymentAuthorizationSettingsDeploymentSource, PaymentAuthorizationSettingsDeploymentStep, SummaryDeploymentStepDisplayDriver<PaymentAuthorizationSettingsDeploymentStep>>();
    }
}

/// <summary>
/// Describes the recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, PaymentAuthorizationSettingsRecipeStep>();
        services.AddDeploymentStepSchema<PaymentAuthorizationSettingsDeploymentStepSchema>();
    }
}
