using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Taxes the lines of an agreement as was agreed, or else as the products they sell are: with the product's tax category,
/// or not at all.
/// </summary>
internal sealed class AgreementProductTax
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer S;

    public AgreementProductTax(IServiceProvider services, IStringLocalizer<AgreementProductTax> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes on a line how the agreement says it is taxed.
    /// </summary>
    /// <param name="addition">The recurring line of the agreement, or <see langword="null"/> for anything else.</param>
    /// <param name="line">The line of the invoice.</param>
    /// <returns>The line.</returns>
    public static DocumentLine WriteAgreed(AgreementAddition addition, DocumentLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        line.TaxCategoryCode = addition?.TaxCategoryCode;
        line.TaxTreatment = addition?.TaxTreatment;
        line.TaxTreatmentReason = addition?.TaxTreatmentReason;

        return line;
    }

    /// <summary>
    /// Writes on each line that names a product how the product is taxed, unless the agreement says how the line is.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task ApplyAsync(IEnumerable<DocumentLine> lines, CancellationToken cancellationToken = default)
    {
        foreach (var sold in lines.Where(line => !string.IsNullOrEmpty(line.ProductId) && string.IsNullOrEmpty(line.TaxCategoryCode) && line.TaxTreatment is null).GroupBy(line => line.ProductId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // One that isn't published any more is still what the agreement sells.
            if (_services.GetService<IContentManager>() is not { } content
                || (await content.GetAsync(sold.Key) ?? await content.GetAsync(sold.Key, VersionOptions.Latest)) is not { } product
                || !product.TryGet<TaxationPart>(out var tax))
            {
                continue;
            }

            foreach (var line in sold)
            {
                line.TaxCategoryCode = tax.TaxCategoryCode;
                line.TaxTreatment = tax.Taxable ? null : TaxTreatment.OutOfScope;
                line.TaxTreatmentReason = tax.Taxable ? null : S["Not taxable"].Value;
            }
        }
    }
}
