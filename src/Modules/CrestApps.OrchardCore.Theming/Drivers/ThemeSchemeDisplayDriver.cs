using System.Globalization;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Theming.Drivers;

/// <summary>
/// The rows of the color schemes list and the cards of the scheme editor.
/// </summary>
internal sealed class ThemeSchemeDisplayDriver : DisplayDriver<ThemeScheme>
{
    private static readonly LocalizationSource _schemeSource = LocalizationSource.Create<ThemeSchemeDisplayDriver>("Scheme");
    private static readonly LocalizationSource _typographySource = LocalizationSource.Create<ThemeSchemeDisplayDriver>("Typography and shape");
    private static readonly LocalizationSource _advancedSource = LocalizationSource.Create<ThemeSchemeDisplayDriver>("Advanced colors");
    private static readonly LocalizationSource _previewSource = LocalizationSource.Create<ThemeSchemeDisplayDriver>("Preview");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeSchemeDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeSchemeDisplayDriver(IStringLocalizer<ThemeSchemeDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(ThemeScheme scheme, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = scheme.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("ThemeScheme_Checkbox_SummaryAdmin", scheme)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("ThemeScheme_Fields_SummaryAdmin", scheme)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeScheme_Swatch_SummaryAdmin", scheme)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Colors:1"),
            View("ThemeScheme_Tags_SummaryAdmin", scheme)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5")
                .RenderWhen(() => Task.FromResult(scheme.IsDefault)),
            View("ThemeScheme_Buttons_SummaryAdmin", scheme).Location("Actions:5"),
            View("ThemeScheme_ActionsMenu_SummaryAdmin", scheme)
                .Location("ActionsMenu:5")
                .RenderWhen(() => Task.FromResult(!scheme.IsDefault)));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(ThemeScheme scheme, BuildEditorContext context)
        => Combine(
            Initialize<ThemeSchemeViewModel>("ThemeSchemeFields_Edit", model => Populate(model, scheme))
                .Location(l => l.Zone("Content", "1").Card(_schemeSource, "10")),
            Initialize<ThemeSchemeViewModel>("ThemeSchemePreview_Edit", model => Populate(model, scheme))
                .Location(l => l.Zone("Content", "2").Card(_previewSource, "20")),
            Initialize<ThemeSchemeViewModel>("ThemeSchemeTypography_Edit", model =>
            {
                Populate(model, scheme);
                model.FontScaleOptions = GetScaleOptions(ThemeTypography.FontScales, scheme.FontScale, value => S["{0} px", (16 * value).ToString("0.##", CultureInfo.CurrentCulture)]);
                model.RadiusScaleOptions = GetScaleOptions(ThemeTypography.RadiusScales, scheme.RadiusScale, value => value switch
                {
                    0 => S["Square"],
                    0.5 => S["Subtle"],
                    1 => S["Default"],
                    _ => S["Round"],
                });
                model.DensityOptions = GetScaleOptions(ThemeTypography.Densities, scheme.Density, value => value switch
                {
                    0.75 => S["Compact"],
                    1 => S["Default"],
                    _ => S["Comfortable"],
                });
                model.ContentWidthOptions = GetContentWidthOptions(scheme.ContentWidth);
            })
                .Location(l => l.Zone("Content", "3").Card(_typographySource, "30")),
            Initialize<ThemeSchemeViewModel>("ThemeSchemeAdvanced_Edit", model => Populate(model, scheme))
                .Location(l => l.Zone("Content", "4").Card(_advancedSource, "40")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ThemeScheme scheme, UpdateEditorContext context)
    {
        var model = new ThemeSchemeViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        scheme.Name = model.Name?.Trim();
        scheme.Position = model.Position;
        scheme.LightNavbar = model.LightNavbar;
        scheme.Primary = model.Primary?.Trim();
        scheme.Deep = model.Deep?.Trim();
        scheme.Ink = model.Ink?.Trim();
        scheme.Accent = model.Accent?.Trim();
        scheme.Hue = model.Hue;
        scheme.Saturation = model.Saturation;
        scheme.OnPrimary = Clean(model.OnPrimary);
        scheme.Page = Clean(model.Page);
        scheme.Tint = Clean(model.Tint);
        scheme.TintDark = Clean(model.TintDark);
        scheme.FontFamily = Clean(model.FontFamily);
        scheme.HeadingFontFamily = Clean(model.HeadingFontFamily);
        scheme.FontScale = model.FontScale;
        scheme.RadiusScale = model.RadiusScale;
        scheme.Density = model.Density;
        scheme.ContentWidth = model.ContentWidth;

        return Edit(scheme, context);
    }

    private static void Populate(ThemeSchemeViewModel model, ThemeScheme scheme)
    {
        model.Name = scheme.Name;
        model.Position = scheme.Position;
        model.LightNavbar = scheme.LightNavbar;
        model.Primary = scheme.Primary;
        model.Deep = scheme.Deep;
        model.Ink = scheme.Ink;
        model.Accent = scheme.Accent;
        model.Hue = scheme.Hue;
        model.Saturation = scheme.Saturation;
        model.OnPrimary = scheme.OnPrimary;
        model.Page = scheme.Page;
        model.Tint = scheme.Tint;
        model.TintDark = scheme.TintDark;
        model.FontFamily = scheme.FontFamily;
        model.HeadingFontFamily = scheme.HeadingFontFamily;
        model.FontScale = scheme.FontScale ?? 1;
        model.RadiusScale = scheme.RadiusScale ?? 1;
        model.Density = scheme.Density ?? 1;
        model.ContentWidth = scheme.ContentWidth;
    }

    // The values are written in the culture of the request, as the form is bound. A value a recipe set that is not one of
    // the steps is offered too, so saving the form keeps it.
    private List<SelectListItem> GetScaleOptions(IReadOnlyList<double> steps, double? current, Func<double, string> getLabel)
    {
        var options = steps
            .Select(step => new SelectListItem(getLabel(step), step.ToString(CultureInfo.CurrentCulture)))
            .ToList();

        if (current is { } value && !steps.Contains(value))
        {
            options.Add(new SelectListItem(S["Custom ({0})", value], value.ToString(CultureInfo.CurrentCulture)));
        }

        return options;
    }

    private List<SelectListItem> GetContentWidthOptions(int? current)
    {
        var options = new List<SelectListItem>
        {
            new(S["The theme's own widths"], string.Empty),
        };

        options.AddRange(ThemeTypography.ContentWidths.Select(width => new SelectListItem(
            width switch
            {
                1140 => S["Narrow ({0} px)", width],
                1440 => S["Wide ({0} px)", width],
                _ => S["Extra wide ({0} px)", width],
            },
            width.ToString(CultureInfo.InvariantCulture))));

        if (current is { } value && !ThemeTypography.ContentWidths.Contains(value))
        {
            options.Add(new SelectListItem(S["Custom ({0} px)", value], value.ToString(CultureInfo.InvariantCulture)));
        }

        return options;
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
