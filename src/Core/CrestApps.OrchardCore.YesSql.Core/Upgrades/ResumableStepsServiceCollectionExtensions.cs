using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Registers resumable steps.
/// </summary>
public static class ResumableStepsServiceCollectionExtensions
{
    /// <summary>
    /// Registers a resumable step, the service that asks for steps and the job that runs them.
    /// </summary>
    /// <typeparam name="TStep">The step.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddResumableStep<TStep>(this IServiceCollection services)
        where TStep : class, IResumableStep
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ResumableSteps>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IResumableStep, TStep>());
        services.AddJob<ResumableStepsJob>(ResumableStepsJob.Name, ResumableStepsJob.Describe)
            .ReplaceBackgroundTask(ResumableStepsJob.Name, "CrestApps.OrchardCore.YesSql.Core.Upgrades.ResumableStepsBackgroundTask");

        return services;
    }
}
