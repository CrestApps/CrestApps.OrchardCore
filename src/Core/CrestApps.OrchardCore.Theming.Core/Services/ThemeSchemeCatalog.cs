using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Theming.Models;
using OrchardCore.Documents;

namespace CrestApps.OrchardCore.Theming.Core.Services;

/// <summary>
/// The catalog of color schemes. It keeps exactly one of them the site's default: the first scheme is, a scheme saved as
/// the default takes over from the one before it, and deleting the default hands it to the first scheme left.
/// </summary>
public sealed class ThemeSchemeCatalog : NamedCatalog<ThemeScheme>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeSchemeCatalog"/> class.
    /// </summary>
    /// <param name="documentManager">The document manager that keeps the schemes, cached.</param>
    public ThemeSchemeCatalog(IDocumentManager<DictionaryDocument<ThemeScheme>> documentManager)
        : base(documentManager)
    {
    }

    /// <summary>
    /// Orders schemes the way pickers and lists show them.
    /// </summary>
    /// <param name="schemes">The schemes.</param>
    /// <returns>The schemes in order.</returns>
    public static IOrderedEnumerable<ThemeScheme> Order(IEnumerable<ThemeScheme> schemes)
        => schemes
            .OrderBy(scheme => scheme.Position)
            .ThenBy(scheme => scheme.Name, StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    protected override IEnumerable<ThemeScheme> GetSortable(QueryContext context, IEnumerable<ThemeScheme> records)
        => Order(base.GetSortable(context, records));

    /// <inheritdoc/>
    protected override void Saving(ThemeScheme record, DictionaryDocument<ThemeScheme> document)
    {
        base.Saving(record, document);

        var defaults = document.Records.Values
            .Where(scheme => scheme.IsDefault && scheme.ItemId != record.ItemId)
            .ToArray();

        if (!record.IsDefault)
        {
            record.IsDefault = defaults.Length == 0;

            return;
        }

        foreach (var scheme in defaults)
        {
            scheme.IsDefault = false;
        }
    }

    /// <inheritdoc/>
    protected override void Deleting(ThemeScheme model, DictionaryDocument<ThemeScheme> document)
    {
        var others = document.Records.Values.Where(scheme => scheme.ItemId != model.ItemId).ToArray();

        if (others.Length > 0 && !others.Any(scheme => scheme.IsDefault))
        {
            Order(others).First().IsDefault = true;
        }
    }
}
