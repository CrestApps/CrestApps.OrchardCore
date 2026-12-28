using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using CrestApps.OrchardCore.Theming.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Theming.Handlers;

/// <summary>
/// Stamps color schemes, reads them from recipes, and checks them: a unique name, valid colors, a font that can be
/// written in a stylesheet, and scales in their range.
/// </summary>
internal sealed class ThemeSchemeHandler : AuditedCatalogEntryHandlerBase<ThemeScheme>
{
    private const int MaxNameLength = 100;

    // The darkest page dark text still reads on comfortably, muted text included.
    private const double MinPageLuminance = 0.6;

    private readonly INamedCatalog<ThemeScheme> _catalog;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeSchemeHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="catalog">The catalog names are looked up in.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeSchemeHandler(
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        INamedCatalog<ThemeScheme> catalog,
        IStringLocalizer<ThemeSchemeHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _catalog = catalog;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<ThemeScheme> context, CancellationToken cancellationToken = default)
    {
        var scheme = context.Model;

        scheme.Name = scheme.Name?.Trim();

        if (string.IsNullOrEmpty(scheme.Name))
        {
            Fail(S["Name is required."], nameof(ThemeScheme.Name));
        }
        else if (scheme.Name.Length > MaxNameLength)
        {
            Fail(S["The name can have at most {0} characters.", MaxNameLength], nameof(ThemeScheme.Name));
        }
        else if (await _catalog.FindByNameAsync(scheme.Name, cancellationToken) is { } existing && existing.ItemId != scheme.ItemId)
        {
            Fail(S["Another scheme has this name."], nameof(ThemeScheme.Name));
        }

        scheme.Primary = CheckColor(scheme.Primary, nameof(ThemeScheme.Primary), S["Primary"]);
        scheme.Deep = CheckColor(scheme.Deep, nameof(ThemeScheme.Deep), S["Deep"]);
        scheme.Ink = CheckColor(scheme.Ink, nameof(ThemeScheme.Ink), S["Ink"]);
        scheme.Accent = CheckColor(scheme.Accent, nameof(ThemeScheme.Accent), S["Accent"]);
        scheme.OnPrimary = CheckOptionalColor(scheme.OnPrimary, nameof(ThemeScheme.OnPrimary), S["Text on primary"]);
        scheme.Page = CheckOptionalColor(scheme.Page, nameof(ThemeScheme.Page), S["Page"]);
        scheme.Tint = CheckOptionalColor(scheme.Tint, nameof(ThemeScheme.Tint), S["Page tint"]);
        scheme.TintDark = CheckOptionalColor(scheme.TintDark, nameof(ThemeScheme.TintDark), S["Dark page tint"]);

        if (ThemeColor.TryParse(scheme.Page, out var page) && page.Luminance < MinPageLuminance)
        {
            Fail(S["Page: pick a light color. It is the page of light mode, and text on it is dark."], nameof(ThemeScheme.Page));
        }

        CheckRange(scheme.Hue, 0, 360, nameof(ThemeScheme.Hue), S["Surface hue"]);
        CheckRange(scheme.Saturation, 0, 1, nameof(ThemeScheme.Saturation), S["Surface saturation"]);
        CheckRange(scheme.FontScale, ThemeTypography.MinFontScale, ThemeTypography.MaxFontScale, nameof(ThemeScheme.FontScale), S["Font size"]);
        CheckRange(scheme.RadiusScale, ThemeTypography.MinRadiusScale, ThemeTypography.MaxRadiusScale, nameof(ThemeScheme.RadiusScale), S["Corners"]);
        CheckRange(scheme.Density, ThemeTypography.MinDensity, ThemeTypography.MaxDensity, nameof(ThemeScheme.Density), S["Density"]);
        CheckRange(scheme.ContentWidth, ThemeTypography.MinContentWidth, ThemeTypography.MaxContentWidth, nameof(ThemeScheme.ContentWidth), S["Content width"]);

        scheme.FontFamily = CheckFont(scheme.FontFamily, nameof(ThemeScheme.FontFamily), S["Font"]);
        scheme.HeadingFontFamily = CheckFont(scheme.HeadingFontFamily, nameof(ThemeScheme.HeadingFontFamily), S["Heading font"]);

        void Fail(string message, string member)
            => context.Result.Fail(new ValidationResult(message, [member]));

        string CheckColor(string value, string member, string label)
        {
            if (ThemeColor.TryParse(value, out var color))
            {
                return color.ToHex();
            }

            Fail(S["{0}: enter a color as # followed by six hexadecimal digits, such as #0d6efd.", label], member);

            return value;
        }

        string CheckOptionalColor(string value, string member, string label)
            => string.IsNullOrWhiteSpace(value) ? null : CheckColor(value, member, label);

        void CheckRange(double? value, double min, double max, string member, string label)
        {
            // Written so that a value that is not a number fails too.
            if (value is { } number && !(number >= min && number <= max))
            {
                Fail(S["{0}: enter a number from {1} to {2}.", label, min, max], member);
            }
        }

        string CheckFont(string value, string member, string label)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            if (!ThemeTypography.IsValidFontFamily(value))
            {
                Fail(S["{0}: enter font names separated by commas, with only letters, digits, spaces, dashes, underscores and dots.", label], member);
            }

            return value.Trim();
        }
    }
}
