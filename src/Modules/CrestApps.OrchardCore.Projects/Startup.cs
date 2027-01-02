using CrestApps.Core.Services;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Drivers;
using CrestApps.OrchardCore.Projects.Migrations;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Navigation;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Registers projects, their tasks and types, their pages, the scheduler and the extension points other modules use.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ProjectsConstants.CollectionName));
        services.AddProjectsCore();
        services.AddPermissionProvider<ProjectsPermissionsProvider>();
        services.AddIndexProvider<ProjectIndexProvider>();
        services.AddIndexProvider<ProjectMemberIndexProvider>();
        services.AddScoped<IAccessReviewSource, ProjectAccessReviewSource>();
        services.AddPersonalDataContributor<ProjectPersonalDataContributor>();
        services.AddIndexProvider<ProjectTaskIndexProvider>();
        services.AddIndexProvider<ProjectTypeIndexProvider>();
        services.AddIndexProvider<ProjectTemplateIndexProvider>();
        services.AddIndexProvider<ChangeOrderIndexProvider>();
        services.AddDataMigration<ProjectsMigrations>();
        services.AddAdminLists();
        services.AddScoped<ProjectEditor>();
        services.AddScoped<ProjectPageBuilder>();
        services.AddScoped<ProjectReferenceCheck>();
        services.AddScoped<ProjectTimeAccess>();
        services.AddDisplayDriver<Project, ProjectDisplayDriver>();
        services.AddDisplayDriver<ProjectTask, ProjectTaskDisplayDriver>();
        services.AddDisplayDriver<ProjectType, ProjectTypeDisplayDriver>();
        services.AddDisplayDriver<ChangeOrder, ChangeOrderDisplayDriver>();
        services.AddNavigationProvider<ProjectsAdminMenu>();
        services.AddRecordSource<ProjectRecordSource>();
        services.AddRecordSource<ProjectTaskRecordSource>();
        services.AddTimelineAccessProvider<ProjectTimelineAccess>();
        services.AddRateScope<ProjectRateScopeProvider>(RatesConstants.ScopeKinds.Project, LocalizationSource.Create<Startup>("Project"), CrestApps.OrchardCore.Rates.Services.RateScopeOrders.Project);
    }
}

/// <summary>
/// Provides the Projects permissions.
/// </summary>
internal sealed class ProjectsPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ProjectsPermissions.ManageProjects,
        ProjectsPermissions.ViewAllProjects,
        ProjectsPermissions.ViewOwnProjects,
        ProjectsPermissions.ManageProjectTemplates,
        ProjectsPermissions.ApproveChangeOrders,
        ProjectsPermissions.ViewProjectFinancials,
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
