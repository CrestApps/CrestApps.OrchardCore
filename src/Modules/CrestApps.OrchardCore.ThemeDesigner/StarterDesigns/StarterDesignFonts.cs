namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// The fonts a design can use. Each is a list of fonts that come with Windows, macOS, iOS, Android and Linux, so a page asks
/// no other site for one.
/// </summary>
internal static class StarterDesignFonts
{
    private static readonly Dictionary<string, (string Description, string Stack)> _fonts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["system"] = ("The plain sans serif of the visitor's device", "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', sans-serif"),
        ["humanist"] = ("A friendly sans serif, such as Seravek or Gill Sans", "Seravek, 'Gill Sans Nova', Ubuntu, Calibri, 'DejaVu Sans', source-sans-pro, sans-serif"),
        ["geometric"] = ("A round, modern sans serif, such as Avenir", "Avenir, Montserrat, Corbel, 'URW Gothic', source-sans-pro, sans-serif"),
        ["grotesque"] = ("A firm, compact sans serif, such as Franklin Gothic", "Inter, Roboto, 'Helvetica Neue', 'Arial Nova', 'Nimbus Sans', Arial, sans-serif"),
        ["condensed"] = ("A tall, narrow sans serif for posters, such as Bahnschrift or DIN", "'Bahnschrift Condensed', Bahnschrift, 'DIN Condensed', 'DIN Alternate', 'Franklin Gothic Medium Cond', 'Nimbus Sans Narrow', 'Roboto Condensed', 'Arial Narrow', sans-serif"),
        ["oldstyle"] = ("A warm book serif, such as Palatino", "'Iowan Old Style', 'Palatino Linotype', 'URW Palladio L', Palatino, P052, serif"),
        ["transitional"] = ("A clear serif for reading, such as Charter or Cambria", "Charter, 'Bitstream Charter', 'Sitka Text', Cambria, serif"),
        ["didone"] = ("An elegant serif with strong contrast, such as Didot", "Didot, 'Bodoni MT', 'Noto Serif Display', 'URW Palladio L', P052, Sylfaen, serif"),
        ["slab"] = ("A sturdy slab serif, such as Rockwell", "Rockwell, 'Rockwell Nova', 'Roboto Slab', 'DejaVu Serif', 'Sitka Small', serif"),
        ["mono"] = ("A typewriter font, such as Consolas", "ui-monospace, 'Cascadia Code', 'Source Code Pro', Menlo, Consolas, 'DejaVu Sans Mono', monospace"),
    };

    /// <summary>
    /// Gets what each font looks like, by its name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Descriptions { get; } = _fonts.ToDictionary(font => font.Key, font => font.Value.Description, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the value of <c>font-family</c> for a font, or <see langword="null"/> when there is none by the name.
    /// </summary>
    /// <param name="name">The name of the font.</param>
    public static string FindStack(string name)
        => name is not null && _fonts.TryGetValue(name, out var font) ? font.Stack : null;
}
