using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Proposals.Drivers;
using CrestApps.OrchardCore.Proposals.FollowUps;
using CrestApps.OrchardCore.Proposals.Indexes;
using CrestApps.OrchardCore.Proposals.Migrations;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Navigation;
using CrestApps.OrchardCore.Proposals.Recipes;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Proposals.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings.Deployment;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Proposals;

/// <summary>
/// Lets clients sign estimates online and turns what they signed into agreements and invoices.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // A proposal posts hours, a rate and a percentage, which bind the same in every culture.
        services.AddInvariantNumberInputs();

        services.AddAgreementRenewalByProposal();

        services.AddScoped<ProposalScopes>();
        services.AddScoped<ProposalSummary>();
        services.AddScoped<ProposalTermsRenderer>();
        services.AddScoped<ProposalDocumentWriter>();
        services.AddScoped<ProposalSenderAccess>();
        services.AddScoped<ProposalSigners>();
        services.AddScoped<ProposalOfferBuilder>();
        services.AddScoped<ProposalSigningService>();
        services.AddScoped<ProposalClosedEmail>();
        services.AddTemplatedEmails();
        services.AddTemplatedEmailKind(
            ProposalsConstants.EmailGroup,
            ProposalsConstants.ClosedEmailKind,
            LocalizationSource.Create<Startup>("Signed proposal closed without an agreement"),
            LocalizationSource.Create<Startup>("{{ Values.SignerName }}, {{ Values.Number }}, {{ Values.Reason }} and {{ Values.ViewUrl }}"));
        services.AddScoped<ProposalRenewalService>();
        services.AddScoped<IProposalRenewalService>(provider => provider.GetRequiredService<ProposalRenewalService>());
        services.AddScoped<IProposalConversionService, ProposalConversionService>();
        services.AddScoped<IEstimatePageProvider, ProposalPageProvider>();
        services.AddEstimateConversionTarget<ProposalAgreementTarget>();
        services.AddSignatureObserver<ProposalSignatureObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEstimateLifecycleHandler, ProposalLifecycleHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementObserver, ProposalAgreementObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IInvoiceDocumentContributor, ProposalDocumentContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimelineAccessProvider, EstimateTimelineAccess>());
        services.AddJob<ProposalJob>(ProposalJob.Name, ProposalJob.Describe)
            .ReplaceBackgroundTask(ProposalJob.Name, "CrestApps.OrchardCore.Proposals.Services.ProposalBackgroundTask");
        services.AddPersonalDataContributor<ProposalPersonalDataContributor>();
        services.AddIndexProvider<ProposalIndexProvider>();
        services.AddDataMigration<ProposalMigrations>();

        services.AddDisplayDriver<Estimate, ProposalTermsDisplayDriver>();
        services.AddDisplayDriver<Estimate, ProposalStatusDisplayDriver>();
        services.AddDisplayDriver<Agreement, AgreementRenewalProposalDisplayDriver>();
        services.AddSiteDisplayDriver<ProposalSettingsDisplayDriver>();
        services.AddPermissionProvider<ProposalsPermissionProvider>();
        services.AddSiteSettingsPermission(ProposalsConstants.SettingsGroupId, ProposalsPermissions.ManageProposalSettings);
        services.AddNavigationProvider<ProposalSettingsAdminMenu>();
    }
}

/// <summary>
/// Reminds clients of proposals that wait for their signature.
/// </summary>
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class FollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddFollowUpKind<ProposalFollowUpHandler>(ProposalsConstants.FollowUpKind, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<FollowUpsStartup>("Unsigned proposal");
            kind.Description = LocalizationSource.Create<FollowUpsStartup>("Reminds the client by e-mail that a proposal waits for their signature, until they sign or decline it, or it expires.");
            kind.DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)];
        });
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEstimateObserver, ProposalFollowUpObserver>());
    }
}

/// <summary>
/// Starts workflows when a proposal was converted.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ProposalConvertedEvent, ProposalConvertedEventDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProposalObserver, ProposalWorkflowObserver>());
    }
}

/// <summary>
/// Describes the workflow event to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddWorkflowActivitySchema<ProposalConvertedEventSchema>();
}

/// <summary>
/// Describes the settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, ProposalSettingsSchema>();
}

/// <summary>
/// Exports the settings with a deployment step; Orchard Core's <c>Settings</c> recipe step imports them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddSiteSettingsPropertyDeploymentStep<ProposalSettings, DeploymentStartup>(
            S => S["Proposal settings"],
            S => S["The master agreement clients sign with their first proposal, and whether renewal proposals are sent by themselves."]);
}
