using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.FileStorage.FileSystem;

namespace CrestApps.OrchardCore.DncRegistry.Services;

/// <summary>
/// Registers the store of uploaded do-not-call files.
/// </summary>
internal static class DncFileStoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the store once, whichever features of the module are on.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddDncFileStore(this IServiceCollection services)
    {
        services.TryAddSingleton<ILocalDncFileStore>(serviceProvider =>
        {
            var shellOptions = serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;
            var shellSettings = serviceProvider.GetRequiredService<ShellSettings>();
            var logger = serviceProvider.GetRequiredService<ILogger<FileSystemStore>>();
            var path = Path.Combine(shellOptions.ShellsApplicationDataPath, shellOptions.ShellsContainerName, shellSettings.Name, "DncRegistry");

            return new LocalDncFileStore(new FileSystemStore(path, logger));
        });

        return services;
    }
}
