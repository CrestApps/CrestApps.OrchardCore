using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Drivers;
using CrestApps.OrchardCore.AI.Suggestions.Migrations;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Registers AI suggestions: the store, the suggestion service, the list and the suggestion page.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AISuggestionsConstants.CollectionName));
        services.AddAISuggestionsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AISuggestion>, AISuggestionHandler>());
        services.AddIndexProvider<AISuggestionIndexProvider>()
            .AddIndexNumberReading();
        services.AddDataMigration<AISuggestionsMigrations>();
        services.AddDataMigration<AISuggestionsFeatureDependenciesMigrations>();
        services.AddPermissionProvider<AISuggestionsPermissionsProvider>();
        services.AddDisplayDriver<AISuggestion, AISuggestionDisplayDriver>();
        services.AddNavigationProvider<AISuggestionsAdminMenu>();
    }
}

/// <summary>
/// Provides the AI Suggestions permissions.
/// </summary>
internal sealed class AISuggestionsPermissionsProvider : IPermissionProvider
{
    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(AISuggestionsPermissions.All);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = AISuggestionsPermissions.All,
            },
        ];
}
