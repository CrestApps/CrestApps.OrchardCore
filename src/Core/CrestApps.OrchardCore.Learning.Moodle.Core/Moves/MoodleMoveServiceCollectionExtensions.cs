using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Registers the move from Moodle.
/// </summary>
public static class MoodleMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the sources, the answers and the runs of moves from Moodle.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleMove(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MoodleConstants.MoveCollectionName));
        services.AddIndexProvider<MoodleSourceIndexProvider>();
        services.AddIndexProvider<MoodleMappingIndexProvider>();
        services.AddSingleton<MoodleSourceWorkspaces>();
        services.AddScoped<IMoodleSourceStore, MoodleSourceStore>();
        services.AddScoped<IMoodleSourceService, MoodleSourceService>();
        services.AddScoped<IMoodleMappingService, MoodleMappingService>();
        services.AddScoped<IMoodleRunStore, MoodleRunStore>();
        services.AddScoped<IMoodleRunService, MoodleRunService>();
        services.AddLeasedWorkQueue<MoodleRun>(options => options.CollectionName = MoodleConstants.MoveCollectionName);
        services.AddLeasedWorkRunner<MoodleRun, MoodleRunHandler>();
        services.AddOptions<LeasedWorkRunnerOptions<MoodleRun>>().Configure<IOptions<MoodleMoveOptions>>((runner, options) =>
        {
            // A run is one item that comes back for its next turn. The background task has other work to do in between.
            runner.MaxPerRun = 1;
            runner.Lease = options.Value.Lease;
            runner.WaitDelay = TimeSpan.Zero;
            runner.Backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        });
        services.AddImportLedgerText<MoodleLedgerText>();

        return services;
    }

    /// <summary>
    /// Adds what carries one kind of record.
    /// </summary>
    /// <typeparam name="TCarrier">The carrier.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleRecordCarrier<TCarrier>(this IServiceCollection services)
        where TCarrier : class, IMoodleRecordCarrier
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMoodleRecordCarrier, TCarrier>());

        return services;
    }

    /// <summary>
    /// Adds questions to the answers page.
    /// </summary>
    /// <typeparam name="TSection">The section.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleMappingSection<TSection>(this IServiceCollection services)
        where TSection : class, IMoodleMappingSection
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMoodleMappingSection, TSection>());

        return services;
    }
}
