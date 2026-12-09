using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Shipping.Drivers;

/// <summary>
/// A product's weight and size, the weight and size of variants that differ, and its shipping class. Its rules are in
/// <see cref="ShippingPartRules"/>, which <c>setProductShippingDetails</c> applies too.
/// </summary>
public sealed class ShippingPartDisplayDriver : ContentPartDisplayDriver<ShippingPart>
{
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    public ShippingPartDisplayDriver(ISiteService siteService, IStringLocalizer<ShippingPartDisplayDriver> stringLocalizer)
    {
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ShippingPart part, BuildPartEditorContext context)
        => Initialize<ShippingPartViewModel>(GetEditorShapeType(context), async model =>
        {
            var settings = await _siteService.GetSettingsAsync<ShippingSettings>();

            model.Weight = part.Weight;
            model.Length = part.Length;
            model.Width = part.Width;
            model.Height = part.Height;
            model.ShippingClass = part.ShippingClass;
            model.WeightUnit = settings.WeightUnit;
            model.ShippingClasses = settings.ShippingClasses ?? [];
            model.Variants = ShippingPartRules.GetVariants(part.ContentItem)
                .Select(variant => new ShippingVariantWeightViewModel
                {
                    VariantId = variant.VariantId,
                    Title = variant.Title,
                    Weight = ShippingPartRules.GetVariantWeight(part, variant.VariantId),
                    Length = ShippingPartRules.GetVariantDimensions(part, variant.VariantId)?.Length,
                    Width = ShippingPartRules.GetVariantDimensions(part, variant.VariantId)?.Width,
                    Height = ShippingPartRules.GetVariantDimensions(part, variant.VariantId)?.Height,
                })
                .ToList();
        });

    public override async Task<IDisplayResult> UpdateAsync(ShippingPart part, UpdatePartEditorContext context)
    {
        var model = new ShippingPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!ShippingPartRules.IsWeight(model.Weight))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Weight), S["Enter a weight from 0 to {0}.", ShippingPartRules.MaxWeight]);
        }

        if (!ShippingPartRules.IsSize(model.Length) || !ShippingPartRules.IsSize(model.Width) || !ShippingPartRules.IsSize(model.Height))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Length), S["Enter a length, width and height from 0 to {0}.", ShippingPartRules.MaxSize]);
        }

        part.Weight = model.Weight;
        part.Length = model.Length;
        part.Width = model.Width;
        part.Height = model.Height;
        part.ShippingClass = ShippingPartRules.NormalizeClass(model.ShippingClass);

        // Only the variants the product has now are kept, and only when they weigh something of their own.
        var variantIds = ShippingPartRules.GetVariants(part.ContentItem).Select(variant => variant.VariantId).ToHashSet(StringComparer.Ordinal);

        part.VariantWeights = (model.Variants ?? [])
            .Where(variant => ShippingPartRules.IsVariantWeight(variant.Weight) && variantIds.Contains(variant.VariantId ?? string.Empty))
            .ToDictionary(variant => variant.VariantId, variant => variant.Weight.Value, StringComparer.Ordinal);

        // A variant's own size counts only with its length, width and height all entered.
        part.VariantDimensions = (model.Variants ?? [])
            .Where(variant => ShippingPartRules.IsVariantSize(variant.Length, variant.Width, variant.Height) &&
                variantIds.Contains(variant.VariantId ?? string.Empty))
            .ToDictionary(
                variant => variant.VariantId,
                variant => new ShippingDimensions
                {
                    Length = variant.Length.Value,
                    Width = variant.Width.Value,
                    Height = variant.Height.Value,
                },
                StringComparer.Ordinal);

        return Edit(part, context);
    }
}
