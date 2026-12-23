using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using OrchardCore.Documents;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Theming.Core.Services;

/// <summary>
/// Resolves the schemes from their cached document, and the visitor's pick from a cookie, so a page is rendered in it by
/// the server rather than repainted after it loads.
/// </summary>
public sealed class ThemeSchemeService : IThemeSchemeService
{
    /// <summary>
    /// The path of the stylesheet, relative to the tenant.
    /// </summary>
    public const string StylesheetPath = "theming/schemes.css";

    private const string CookieSuffix = "-site-theme-scheme";

    // Used when the site has no scheme, so a page never renders without colors. It looks like Bootstrap's own.
    private static readonly ThemeScheme _fallback = new()
    {
        ItemId = "fallback",
        Name = "Gray",
        IsDefault = true,
        Primary = "#0d6efd",
        Deep = "#212529",
        Ink = "#212529",
        Accent = "#6ea8fe",
        Hue = 210,
        Saturation = 0.12,
        Page = "#ffffff",
    };

    private readonly IDocumentManager<DictionaryDocument<ThemeScheme>> _documentManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IMemoryCache _memoryCache;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeSchemeService"/> class.
    /// </summary>
    /// <param name="documentManager">The document manager that keeps the schemes, cached.</param>
    /// <param name="httpContextAccessor">The accessor of the request whose cookie names the visitor's pick.</param>
    /// <param name="memoryCache">The cache of the written stylesheet.</param>
    /// <param name="shellSettings">The tenant, which names the cookie.</param>
    public ThemeSchemeService(
        IDocumentManager<DictionaryDocument<ThemeScheme>> documentManager,
        IHttpContextAccessor httpContextAccessor,
        IMemoryCache memoryCache,
        ShellSettings shellSettings)
    {
        _documentManager = documentManager;
        _httpContextAccessor = httpContextAccessor;
        _memoryCache = memoryCache;

        // A tenant's name can have letters a cookie's name can't.
        CookieName = Uri.EscapeDataString(shellSettings.Name) + CookieSuffix;
    }

    /// <inheritdoc/>
    public string CookieName { get; }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ThemeScheme>> ListAsync()
        => GetSchemes(await _documentManager.GetOrCreateImmutableAsync());

    /// <inheritdoc/>
    public async Task<ThemeScheme> GetDefaultAsync()
        => GetDefault(await ListAsync());

    /// <inheritdoc/>
    public async Task<ThemeScheme> GetCurrentAsync()
    {
        var schemes = await ListAsync();

        if (schemes.Count > 1 &&
            _httpContextAccessor.HttpContext?.Request.Cookies.TryGetValue(CookieName, out var picked) == true &&
            schemes.FirstOrDefault(scheme => string.Equals(scheme.ItemId, picked, StringComparison.Ordinal)) is { } scheme)
        {
            return scheme;
        }

        return GetDefault(schemes);
    }

    /// <inheritdoc/>
    public async Task<string> GetStylesheetUrlAsync()
        => $"~/{StylesheetPath}?v={(await GetStylesheetAsync()).Version}";

    /// <summary>
    /// Gets the stylesheet of every scheme. It is written once per change of the schemes and then read from memory.
    /// </summary>
    /// <returns>The CSS and its version.</returns>
    public async Task<(string Css, string Version)> GetStylesheetAsync()
    {
        var document = await _documentManager.GetOrCreateImmutableAsync();

        var stylesheet = _memoryCache.GetOrCreate($"{nameof(ThemeSchemeService)}:{document.Identifier}", entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromHours(1);

            var css = ThemeSchemeStylesheet.Build(GetSchemes(document));

            return new Stylesheet(css, ThemeSchemeStylesheet.ComputeVersion(css));
        });

        return (stylesheet.Css, stylesheet.Version);
    }

    private static ThemeScheme[] GetSchemes(DictionaryDocument<ThemeScheme> document)
        => document.Records.Count == 0 ? [_fallback] : [.. ThemeSchemeCatalog.Order(document.Records.Values)];

    private static ThemeScheme GetDefault(IReadOnlyList<ThemeScheme> schemes)
        => schemes.FirstOrDefault(scheme => scheme.IsDefault) ?? schemes[0];

    private sealed record Stylesheet(string Css, string Version);
}
