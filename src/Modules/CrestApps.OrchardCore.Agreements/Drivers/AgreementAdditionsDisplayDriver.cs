using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Recurring Lines card of the agreement editor, for people who may see agreement money: what is billed each period,
/// its quantity (fixed or read from a source on the billing day), price, cost and pro-rata policy.
/// </summary>
internal sealed class AgreementAdditionsDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _recurringLinesSource = LocalizationSource.Create<AgreementAdditionsDisplayDriver>("Recurring lines");

    private readonly IEnumerable<IAdditionQuantitySource> _sources;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly LinkGenerator _linkGenerator;
    private readonly IContentManager _contentManager;
    private readonly IEnumerable<INamedCatalog<TaxCategory>> _taxCategories;

    internal readonly IStringLocalizer S;

    public AgreementAdditionsDisplayDriver(
        IEnumerable<IAdditionQuantitySource> sources,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizerFactory localizerFactory,
        LinkGenerator linkGenerator,
        IContentManager contentManager,
        IEnumerable<INamedCatalog<TaxCategory>> taxCategories,
        IStringLocalizer<AgreementAdditionsDisplayDriver> stringLocalizer)
    {
        _linkGenerator = linkGenerator;
        _contentManager = contentManager;
        _taxCategories = taxCategories;
        _sources = sources;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <summary>
    /// The name the card's fields are posted under. Each card of the editor has its own, as each has a list named
    /// <c>Rows</c>.
    /// </summary>
    internal const string FieldPrefix = "AgreementAdditions";

    public override async Task<IDisplayResult> EditAsync(Agreement agreement, BuildEditorContext context)
    {
        if (!await CanSeeMoneyAsync())
        {
            return null;
        }

        return BuildEditor(agreement, []);
    }

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        if (!await CanSeeMoneyAsync())
        {
            return null;
        }

        var model = new AgreementAdditionsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var rows = model.Rows ?? [];
        var keys = AgreementRepeaterRows.KeysOfKept(rows, await AgreementRepeaterRows.ReadPostedKeysAsync(context.Updater, $"{Prefix}.{nameof(model.Rows)}"), Keeps);
        var existing = (agreement.Additions ?? []).Where(addition => !string.IsNullOrEmpty(addition.Id)).ToDictionary(addition => addition.Id, StringComparer.Ordinal);
        agreement.Additions = [.. rows
            .Where(Keeps)
            .Select(row =>
            {
                var addition = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var found) ? found : new AgreementAddition { Id = Guid.NewGuid().ToString("n")[..12] };
                addition.Description = row.Description?.Trim();
                addition.ProductId = string.IsNullOrWhiteSpace(row.ProductId) ? null : row.ProductId.Trim();
                addition.Quantity = row.Quantity;
                addition.QuantitySource = string.IsNullOrWhiteSpace(row.QuantitySource) ? null : row.QuantitySource;
                addition.UnitPrice = row.UnitPrice;
                addition.UnitCost = row.UnitCost;
                addition.Frequency = row.Frequency;
                addition.Timing = row.Timing;
                addition.ProRata = row.ProRata;
                addition.Start = row.Start;
                addition.End = row.End;
                addition.TaxCategoryCode = string.IsNullOrWhiteSpace(row.TaxCategoryCode) ? null : row.TaxCategoryCode;

                if (addition.TaxTreatment != row.TaxTreatment)
                {
                    addition.TaxTreatment = row.TaxTreatment;
                    addition.TaxTreatmentReason = null;
                }

                return addition;
            })];

        return BuildEditor(agreement, keys);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(Agreement model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";

    // A removed row, or a new one left without a description, is dropped.
    private static bool Keeps(AdditionRowViewModel row)
        => !row.Remove && !(row.IsNew && string.IsNullOrWhiteSpace(row.Description));

    private ShapeResult BuildEditor(Agreement agreement, IReadOnlyList<string> postedKeys)
        => Initialize<AgreementAdditionsViewModel>("AgreementAdditions_Edit", async model =>
        {
            model.Currency = agreement.Currency;
            model.Rows = [.. (agreement.Additions ?? []).Select(ToRow)];
            model.RowKeys = postedKeys;
            model.Sources = [.. _sources.Select(source => new SelectListItem(_localizerFactory.Localize(source.DisplayName).Value, source.Kind))];

            model.TaxCategories = await GetTaxCategoriesAsync(model.Rows);

            // The product picker searches Products' catalog; without the Products feature the route is missing and a
            // line keeps the product it has.
            model.ProductSearchUrl = _httpContextAccessor.HttpContext is { } httpContext
                ? _linkGenerator.GetPathByName(httpContext, ProductSearchRouteName)
                : null;

            var productIds = model.Rows.Select(row => row.ProductId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

            if (productIds.Length > 0)
            {
                model.ProductNames = (await _contentManager.GetAsync(productIds, VersionOptions.Latest))
                    .Where(product => !string.IsNullOrEmpty(product.DisplayText))
                    .ToDictionary(product => product.ContentItemId, product => product.DisplayText, StringComparer.Ordinal);
            }
        }).Location(l => l.Zone("Content", "4").Card(_recurringLinesSource, "40"));

    /// <summary>
    /// The name of Products' product search route, the one the merchant's product pickers read.
    /// </summary>
    internal const string ProductSearchRouteName = "CrestApps.Products.ProductSearch";

    private static AdditionRowViewModel ToRow(AgreementAddition addition)
        => new()
        {
            Id = addition.Id,
            Description = addition.Description,
            ProductId = addition.ProductId,
            Quantity = addition.Quantity,
            QuantitySource = addition.QuantitySource,
            UnitPrice = addition.UnitPrice,
            UnitCost = addition.UnitCost,
            Frequency = addition.Frequency,
            Timing = addition.Timing,
            ProRata = addition.ProRata,
            Start = addition.Start,
            End = addition.End,
            TaxCategoryCode = addition.TaxCategoryCode,
            TaxTreatment = addition.TaxTreatment,
        };

    // Those of the Taxation feature, and one a line still has though it was deleted.
    private async Task<IReadOnlyList<SelectListItem>> GetTaxCategoriesAsync(IEnumerable<AdditionRowViewModel> rows)
    {
        if (_taxCategories.FirstOrDefault() is not { } catalog)
        {
            return [];
        }

        var items = (await catalog.GetAllAsync())
            .Where(category => !string.IsNullOrEmpty(category.Code))
            .OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(category => new SelectListItem(string.IsNullOrEmpty(category.Name) ? category.Code : category.Name, category.Code))
            .ToList();

        items.AddRange(rows
            .Select(row => row.TaxCategoryCode)
            .Where(code => !string.IsNullOrEmpty(code) && !items.Exists(item => string.Equals(item.Value, code, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToList()
            .Select(code => new SelectListItem(code, code)));

        return items;
    }

    private async Task<bool> CanSeeMoneyAsync()
        => await _authorizationService.CanSeeAgreementMoneyAsync(_httpContextAccessor);
}
