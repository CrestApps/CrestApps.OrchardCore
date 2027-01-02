using System.Globalization;
using System.Text.Json.Nodes;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Products.Core.Listing;

/// <summary>
/// Reads the fields a store added to its product types (a supplier, a pack size, a color), whatever they are called, so a
/// screen or tool can show them beside what it knows about the product.
/// </summary>
/// <remarks>
/// Long text is left out. A reader of staff data checks that the person may view the product first.
/// </remarks>
public sealed class ProductFieldReader
{
    private const int MaxFields = 40;

    private const int MaxTextLength = 200;

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ProductAttributeCatalog _catalog;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductFieldReader"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="catalog">The catalog that knows the fields of a product type.</param>
    /// <param name="localClock">The local clock.</param>
    public ProductFieldReader(
        IContentDefinitionManager contentDefinitionManager,
        ProductAttributeCatalog catalog,
        ILocalClock localClock)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _catalog = catalog;
        _localClock = localClock;
    }

    /// <summary>
    /// Reads the fields of a product that hold a value, in the order of its type.
    /// </summary>
    /// <param name="product">The product.</param>
    /// <returns>The values; empty when the type has no fields, or none is filled in.</returns>
    public async Task<IReadOnlyList<ProductFieldValue>> ReadAsync(ContentItem product)
    {
        ArgumentNullException.ThrowIfNull(product);

        if (await _contentDefinitionManager.GetTypeDefinitionAsync(product.ContentType) is not { } definition)
        {
            return [];
        }

        var content = (JsonObject)product.Content;
        var fields = new List<ProductFieldValue>();

        foreach (var field in _catalog.GetFields(definition))
        {
            if (fields.Count == MaxFields)
            {
                break;
            }

            var kind = field.Provider.GetValueKind(field.Field);

            // A field nobody filled in says nothing, where a provider may read an empty yes-or-no field as "no".
            if (kind == ProductAttributeValueKind.RichText || content[field.Part.Name]?[field.Field.Name] is not JsonObject stored)
            {
                continue;
            }

            var settings = field.Field.GetSettings<ProductAttributeSettings>();
            var values = (await field.Provider.GetValuesAsync(new ProductAttributeValueContext
            {
                ContentItem = product,
                Field = field.Field,
                Value = stored,
                Key = field.Field.Name,
                Settings = settings,
            })).ToArray();

            var value = field.Field.FieldDefinition.Name == "DateTimeField" && values.Length > 0 && values[0].Date is { } utc
                ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(utc, DateTimeKind.Utc))).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : ToValue(kind, values);

            if (value is not null)
            {
                fields.Add(new ProductFieldValue(field.Field.Name, string.IsNullOrWhiteSpace(settings.Label) ? field.Field.DisplayName() : settings.Label, value));
            }
        }

        return fields;
    }

    private static object ToValue(ProductAttributeValueKind kind, ProductAttributeValue[] values)
    {
        if (values.Length == 0)
        {
            return null;
        }

        if (kind == ProductAttributeValueKind.Boolean)
        {
            return string.Equals(values[0].Text, "true", StringComparison.OrdinalIgnoreCase);
        }

        if (kind == ProductAttributeValueKind.Number)
        {
            return values[0].Number;
        }

        var text = kind == ProductAttributeValueKind.Date && values[0].Date is { } date
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : string.Join(", ", values.Select(value => string.IsNullOrWhiteSpace(value.Label) ? value.Text : value.Label).Where(text => !string.IsNullOrWhiteSpace(text)));

        return text.Length == 0
            ? null
            : text.Length > MaxTextLength ? string.Concat(text.AsSpan(0, MaxTextLength), "…") : text;
    }
}
