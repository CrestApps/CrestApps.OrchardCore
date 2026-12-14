using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of AI Suggestions.
/// </summary>
public static class AISuggestionsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the suggestion store and manager, the suggestion service and the default model. The feature that imports
    /// suggestions registers their rules (<c>AISuggestionHandler</c>), so a recipe and the editor check the same set.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAISuggestionsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.TryAddScoped<AISuggestionStore>();
        services.TryAddScoped<ICatalog<AISuggestion>>(provider => provider.GetRequiredService<AISuggestionStore>());
        services.TryAddScoped<ICatalogManager<AISuggestion>>(provider => new CatalogManager<AISuggestion>(
            provider.GetRequiredService<AISuggestionStore>(),
            provider.GetServices<ICatalogEntryHandler<AISuggestion>>(),
            provider.GetRequiredService<ILogger<CatalogManager<AISuggestion>>>()));
        services.TryAddScoped<IAISuggestionModel, DeploymentAISuggestionModel>();
        services.TryAddScoped<IAISuggestionService, DefaultAISuggestionService>();
        services.TryAddScoped<AISuggestionAccess>();

        return services;
    }
}
