using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Products.Recipes;

/// <summary>
/// Describes <see cref="ProductListingPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProductListingPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProductListingPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Turns a content item into a product listing page: which products it shows, how visitors can filter and sort them, and how the results are laid out.",
            (nameof(ProductListingPart.ContentTypes), TextList("The product content types the page lists. Every type with a product part is listed when empty.")),
            (nameof(ProductListingPart.ShowFilters), Flag("Whether visitors can filter the products. When off, the page lists its products without filters and ignores filters in the address.")),
            (nameof(ProductListingPart.AutomaticFacets), Flag("Whether the page offers a filter for every filterable attribute of its content types, in field order, instead of the configured Facets.")),
            (nameof(ProductListingPart.Facets), ListOf(Record(
                "One filter offered on a listing page.",
                (nameof(ProductListingFacet.Key), Text("The short key the filter uses in the page's URL, such as make or year.")),
                (nameof(ProductListingFacet.AttributeKey), Text("The attribute the filter works on: a field name or a key from ProductAttributeKeys.")),
                (nameof(ProductListingFacet.Label), Text("The label shown above the filter. The attribute's label is used when it is empty.")),
                (nameof(ProductListingFacet.Kind), Choice<ProductFacetKind>("How the filter is presented and what it matches.")),
                (nameof(ProductListingFacet.Level), WholeNumber("For a taxonomy attribute, the term depth the filter offers: 1 for top-level terms such as a make, 2 for their children such as a model. Every term is offered when it is empty.", optional: true)),
                (nameof(ProductListingFacet.DependsOn), Text("The key of another filter that must have a selection before this one is shown, such as the make filter for the model filter.")),
                (nameof(ProductListingFacet.Collapsed), Flag("Whether the filter starts collapsed.")),
                (nameof(ProductListingFacet.MaxVisible), WholeNumber("How many options are shown before a \"See more\" link. Every option is shown when it is 0.")),
                (nameof(ProductListingFacet.Style), Text("The name of the style the filter is drawn in: one of ProductFacetStyles or a style another module registered in ProductFacetStyleOptions. A list is drawn when it is empty.")),
                (nameof(ProductListingFacet.ShowRanges), Flag("Whether a range filter offers ready-made ranges, such as \"Up to $50\", above its inputs.")),
                (nameof(ProductListingFacet.Ranges), ListOf(Record(
                    "A ready-made range offered above a range filter, such as $25 to $75.",
                    (nameof(ProductFacetRange.Min), DecimalNumber("The lowest value, or null for a range with no lower end (\"Up to $25\").", optional: true)),
                    (nameof(ProductFacetRange.Max), DecimalNumber("The highest value, or null for a range with no upper end (\"$75 and up\").", optional: true))), "The ready-made ranges a range filter offers. Round ranges are worked out from the products' values when it is empty."))), "The filters offered, in the order they are shown.")),
            (nameof(ProductListingPart.ShowSorting), Flag("Whether visitors can change the sort. When off, the products are always in the order of the DefaultSort.")),
            (nameof(ProductListingPart.AutomaticSorts), Flag("Whether the page offers the standard sorts plus every sortable attribute, instead of the configured Sorts.")),
            (nameof(ProductListingPart.Sorts), ListOf(Record(
                "One sort option offered on a listing page.",
                (nameof(ProductListingSort.Key), Text("The short key the sort uses in the page's URL, such as price-asc.")),
                (nameof(ProductListingSort.Label), Text("The label shown in the sort list.")),
                (nameof(ProductListingSort.AttributeKey), Text("The attribute sorted on: a sortable field name or a key from ProductAttributeKeys.")),
                (nameof(ProductListingSort.Descending), Flag("Whether the highest values come first."))), "The sort options offered, in the order they are listed.")),
            (nameof(ProductListingPart.DefaultSort), Text("The key of the sort applied when the visitor picks none.")),
            (nameof(ProductListingPart.DefaultView), Choice<ProductListingView>("The layout the results open in.")),
            (nameof(ProductListingPart.AllowViewSwitching), Flag("Whether visitors may switch between the grid and the list layouts.")),
            (nameof(ProductListingPart.ImageAspectRatio), Choice<ProductImageAspectRatio>("The shape of product images on the listing's cards.")),
            (nameof(ProductListingPart.PageSizes), ListOf(RecipeStepSchemaBuilders.Integer(), "The page sizes visitors can pick from.")),
            (nameof(ProductListingPart.Paging), Choice<ProductListingPaging>("How visitors move through the pages: numbered pages, a \"Load more\" button, or infinite scroll.")),
            (nameof(ProductListingPart.DefaultPageSize), WholeNumber("The page size used when the visitor picks none.")),
            (nameof(ProductListingPart.EnableKeywordSearch), Flag("Whether visitors can search the listing by keyword.")),
            (nameof(ProductListingPart.IndexProfileName), Text("The name of the product search index (an Orchard Core index profile) the listing searches. The database search is used when it is empty, or when the index cannot be reached.")));
}
