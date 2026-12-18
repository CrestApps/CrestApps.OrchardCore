using CrestApps.OrchardCore.Seo.Models;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Seo.Migrations;

/// <summary>
/// Defines the attachable Search Optimization part.
/// </summary>
internal sealed class SearchOptimizationPartMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SearchOptimizationPartMigrations"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public SearchOptimizationPartMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <summary>
    /// Defines the part.
    /// </summary>
    /// <returns>The version of the migration.</returns>
    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterPartDefinitionAsync(nameof(SearchOptimizationPart), part => part
            .Attachable()
            .WithDisplayName("Search Optimization")
            .WithDescription("The keyphrase and questions a page targets, for the SEO audit and the AI review, and whether the page is offered to AI agents and audited.")
        );

        return 1;
    }
}
