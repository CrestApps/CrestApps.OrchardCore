using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Scheduling;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of Projects.
/// </summary>
public static class ProjectsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the stores, managers, handlers, access service, scheduler and commands of projects and their tasks, types and
    /// templates, and their number series.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddProjectsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddCatalog<Project, ProjectStore, ProjectHandler>();
        services.AddCatalog<ProjectTask, ProjectTaskStore, ProjectTaskHandler>();
        services.AddCatalog<ProjectType, ProjectTypeStore, ProjectTypeHandler>();
        services.AddCatalog<ProjectTemplate, ProjectTemplateStore, ProjectTemplateHandler>();
        services.AddCatalog<ChangeOrder, ChangeOrderStore, ChangeOrderHandler>();

        services.TryAddScoped<IProjectAccessService, DefaultProjectAccessService>();
        services.TryAddSingleton<IProjectScheduler, ProjectScheduler>();
        services.TryAddScoped<ProjectCalendarResolver>();
        services.TryAddScoped<IProjectScheduleService, ProjectScheduleService>();
        services.TryAddScoped<ProjectRecordUse>();
        services.TryAddScoped<ProjectContents>();
        services.TryAddScoped<IProjectService, ProjectService>();
        services.TryAddScoped<IProjectTaskService, ProjectTaskService>();
        services.TryAddScoped<ProjectDrafts>();
        services.TryAddScoped<ProjectTemplateService>();
        services.TryAddScoped<IProjectTemplateService>(provider => provider.GetRequiredService<ProjectTemplateService>());
        services.TryAddScoped<IProjectBudgetService, ProjectBudgetService>();
        services.TryAddScoped<IChangeOrderService, ChangeOrderService>();

        services.AddNumberSequence();
        services.AddNumberSeries(ProjectsConstants.NumberSeries.Project, LocalizationSource.Create("Projects", typeof(ProjectsCoreServiceCollectionExtensions)), new NumberSeriesFormat("PRJ-{seq:00000}", 1));
        services.AddNumberSeries(ProjectsConstants.NumberSeries.Task, LocalizationSource.Create("Project tasks", typeof(ProjectsCoreServiceCollectionExtensions)), new NumberSeriesFormat("T-{seq:00000}", 1));
        services.AddNumberSeries(ProjectsConstants.NumberSeries.ChangeOrder, LocalizationSource.Create("Change orders", typeof(ProjectsCoreServiceCollectionExtensions)), new NumberSeriesFormat("CO-{seq:00000}", 1));

        return services;
    }

    private static IServiceCollection AddCatalog<TModel, TStore, THandler>(this IServiceCollection services)
        where TModel : CrestApps.Core.Models.CatalogItem, new()
        where TStore : class, ICatalog<TModel>
        where THandler : class, ICatalogEntryHandler<TModel>
    {
        services.TryAddScoped<TStore>();
        services.TryAddScoped<ICatalog<TModel>>(provider => provider.GetRequiredService<TStore>());
        services.TryAddScoped<ICatalogManager<TModel>>(provider => new CatalogManager<TModel>(
            provider.GetRequiredService<TStore>(),
            provider.GetServices<ICatalogEntryHandler<TModel>>(),
            provider.GetRequiredService<ILogger<CatalogManager<TModel>>>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TModel>, THandler>());

        return services;
    }
}
