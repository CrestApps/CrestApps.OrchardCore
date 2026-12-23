using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Products;

/// <summary>
/// Describes the product listing part, and the listing settings of product types and their fields, to CrestApps Recipes.
/// </summary>
[Feature(ProductConstants.Feature.Listing)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class ListingRecipesSchemaStartup : StartupBase
{
    // The field types the listing reads values from.
    private static readonly string[] _attributeFieldTypes =
    [
        "TextField", "MultiTextField", "NumericField", "BooleanField", "DateField", "DateTimeField", "TimeField",
        "HtmlField", "MarkdownField", "LinkField", "TaxonomyField", "ContentPickerField", "UserPickerField",
    ];

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, ProductListingPartSchemaDefinition>();
        services.AddContentPartSettingsSchema(nameof(ProductPart), nameof(ProductPageSettings), ProductPageSettingsSchema.Build);
        services.AddContentFieldSettingsSchema(nameof(ProductAttributeSettings), ProductAttributeSettingsSchema.Build, _attributeFieldTypes);
    }
}
