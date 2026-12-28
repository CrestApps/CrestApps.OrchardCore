using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.BusinessDocuments;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Core.Indexes;
using CrestApps.OrchardCore.Signatures.Drivers;
using CrestApps.OrchardCore.Signatures.Migrations;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Navigation;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Signatures.Workflows;
using CrestApps.OrchardCore.Timeline;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Settings.Deployment;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Signatures;

/// <summary>
/// The Signatures feature: the store of signature requests, the public signing page, the admin pages, the settings, the
/// certificate document kind and the e-mail that sends the link.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(SignaturesConstants.CollectionName));
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(SignatureWork.CollectionName));
        services.AddSignaturesCore();
        services.AddIndexProvider<SignatureRequestIndexProvider>();
        services.AddDataMigration<SignaturesMigrations>();
        services.AddAttachmentAccessProvider<SignatureRequestAttachmentAccessProvider>();
        services.AddJob<SignatureFollowUpJob>(SignatureFollowUpJob.Name, SignatureFollowUpJob.Describe)
            .ReplaceBackgroundTask(SignatureFollowUpJob.Name, "CrestApps.OrchardCore.Signatures.Services.SignatureFollowUpBackgroundTask");

        services.AddPermissionProvider<SignaturesPermissionProvider>();
        services.AddNavigationProvider<SignaturesAdminMenu>();
        services.AddDisplayDriver<SignatureRequest, SignatureRequestDisplayDriver>();
        services.AddSiteDisplayDriver<SignatureSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(SignaturesConstants.SettingsGroupId, SignaturesPermissions.ManageSignatureRequests);

        services.AddBusinessDocumentKind(SignaturesConstants.CertificateDocumentKind, LocalizationSource.Create<Startup>("Signature certificate"));
        services.AddTemplatedEmails();
        services.AddTemplatedEmailKind(
            SignaturesConstants.EmailGroup,
            SignaturesConstants.EmailKinds.Request,
            LocalizationSource.Create<Startup>("Signing link sent to a signer"),
            LocalizationSource.Create<Startup>("{{ Values.SignUrl }} (the signing link), {{ Values.DocumentTitle }} and {{ Values.SignerName }}"));
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapAreaControllerRoute(
            name: SignaturesConstants.RouteNames.Sign,
            areaName: SignaturesConstants.Features.Signatures,
            pattern: "sign/{token}",
            defaults: new { controller = "Sign", action = "Index" });

        routes.MapAreaControllerRoute(
            name: SignaturesConstants.RouteNames.Document,
            areaName: SignaturesConstants.Features.Signatures,
            pattern: "sign/document/{link}",
            defaults: new { controller = "Sign", action = "Document" });

        routes.MapAreaControllerRoute(
            name: SignaturesConstants.RouteNames.Decline,
            areaName: SignaturesConstants.Features.Signatures,
            pattern: "sign/document/{link}/decline",
            defaults: new { controller = "Sign", action = "Decline" });

        routes.MapAreaControllerRoute(
            name: SignaturesConstants.RouteNames.SignedCopy,
            areaName: SignaturesConstants.Features.Signatures,
            pattern: "sign/document/{link}/signed-copy",
            defaults: new { controller = "Sign", action = "SignedCopy" });
    }
}

/// <summary>
/// Writes the history of every signature request on the timeline of the record signed, and erases a person from it, when
/// the Timeline feature is on.
/// </summary>
[RequireFeatures(TimelineConstants.Features.Timeline)]
public sealed class TimelineStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSignatureObserver<SignatureTimelineObserver>();
        services.AddPersonalDataContributor<SignatureTimelinePersonalDataContributor>();
    }
}

/// <summary>
/// Adds the signature workflow events and the Request Signature task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSignatureObserver<SignatureWorkflowObserver>();
        services.AddActivity<SignatureRequestedEvent, SignatureRequestedEventDisplayDriver>();
        services.AddActivity<SignedEvent, SignedEventDisplayDriver>();
        services.AddActivity<SignatureDeclinedEvent, SignatureDeclinedEventDisplayDriver>();
        services.AddActivity<RequestSignatureTask, RequestSignatureTaskDisplayDriver>();
    }
}

/// <summary>
/// Describes the signature workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<SignatureRequestedEventSchema>()
            .AddWorkflowActivitySchema<SignedEventSchema>()
            .AddWorkflowActivitySchema<SignatureDeclinedEventSchema>()
            .AddWorkflowActivitySchema<RequestSignatureTaskSchema>();
    }
}

/// <summary>
/// Exports the signature settings, with the consent text and its version, with a deployment; Orchard Core's Settings
/// recipe step imports them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<SignatureSettings, DeploymentStartup>(
            S => S["Signature settings"],
            S => S["How the evidence of a signature keeps network addresses, the consent text shown above every signature and its version, and how long a signing link works."]);
    }
}

/// <summary>
/// Provides the signature permissions to administrators.
/// </summary>
internal sealed class SignaturesPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        SignaturesPermissions.ManageSignatureRequests,
        SignaturesPermissions.ViewSignatureRequests,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
