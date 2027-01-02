using CrestApps.OrchardCore.FileStorage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Registers the archive.
/// </summary>
public static class MoodleArchiveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the archive and its protected files.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleArchive(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MoodleConstants.ArchiveCollectionName));
        services.AddIndexProvider<MoodleArchiveItemIndexProvider>();
        services.AddScoped<IMoodleArchiveStore, MoodleArchiveStore>();
        services.AddScoped<MoodleArchiveAccess>();
        services.AddProtectedFileArea<MoodleArchiveFiles>("MoodleArchive");
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProtectedFileAccessPolicy<MoodleArchiveFiles>, MoodleArchiveFilePolicy>());

        return services;
    }
}
