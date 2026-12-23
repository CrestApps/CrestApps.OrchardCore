using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.TenantHierarchy.Recipes.Workflows;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// Registers the workflow tasks that create, suspend and resume child tenants of a parent tenant when Workflows is on.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Parent)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class ParentWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ChildTenantAutomationService>();

        services.AddActivity<CreateChildTenantTask, CreateChildTenantTaskDisplayDriver>();
        services.AddActivity<SuspendChildTenantTask, ChildTenantStateTaskDisplayDriver<SuspendChildTenantTask>>();
        services.AddActivity<ResumeChildTenantTask, ChildTenantStateTaskDisplayDriver<ResumeChildTenantTask>>();
    }
}

/// <summary>
/// Describes the child tenant workflow tasks to CrestApps Recipes.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Parent)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class ParentWorkflowsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<CreateChildTenantTaskSchema>()
            .AddWorkflowActivitySchema<SuspendChildTenantTaskSchema>()
            .AddWorkflowActivitySchema<ResumeChildTenantTaskSchema>();
    }
}
