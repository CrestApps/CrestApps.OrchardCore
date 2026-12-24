using System.Text.Json;
using CrestApps.OrchardCore.Tests.Architecture;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using CrestApps.OrchardCore.Theming.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Theming;

public sealed class ThemeSchemeStylesheetTests
{
    public static TheoryData<string> BuiltInSchemes
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var scheme in ReadBuiltInSchemes())
            {
                data.Add(scheme.Name);
            }

            return data;
        }
    }

    [Fact]
    public void BuiltInSchemes_HaveOneDefault_AndUniqueNames()
    {
        var schemes = ReadBuiltInSchemes();

        Assert.Equal(7, schemes.Count);
        Assert.Single(schemes, scheme => scheme.IsDefault);
        Assert.Equal(schemes.Count, schemes.Select(scheme => scheme.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [MemberData(nameof(BuiltInSchemes))]
    public void Palette_OfABuiltInScheme_IsReadable(string name)
        => AssertReadable(ReadBuiltInSchemes().Single(scheme => scheme.Name == name));

    [Theory]
    [InlineData("#ffff00", "#ffffff", "#eeeeee", "#ffff99")]
    [InlineData("#000000", "#000000", "#000000", "#000000")]
    [InlineData("#ff0000", "#00ff00", "#0000ff", "#ff00ff")]
    [InlineData("#777777", "#777777", "#777777", "#777777")]
    public void Palette_OfAwkwardColors_IsReadable(string primary, string deep, string ink, string accent)
        => AssertReadable(new ThemeScheme { Primary = primary, Deep = deep, Ink = ink, Accent = accent });

    [Theory]
    [InlineData("#0d6efd", "#999999")]
    [InlineData("#ffcc00", "#8a8a8a")]
    [InlineData("#0d6efd", "#767676")]
    [InlineData("#0d6efd", "#000000")]
    [InlineData("#ffffff", "#ffffff")]
    public void Palette_OfAPickedTextOnPrimary_IsReadable(string primary, string onPrimary)
        => AssertReadable(new ThemeScheme { Primary = primary, Deep = "#212529", Ink = "#212529", Accent = "#6ea8fe", OnPrimary = onPrimary });

    [Theory]
    [InlineData("#ffffff", "#ffffff", "#ffffff")]
    [InlineData("#00ff00", "#00ff00", "#000000")]
    public void Palette_OfLightDeepAndInkColors_KeepsButtonsReadableUnderThePointer(string deep, string ink, string accent)
        => AssertReadable(new ThemeScheme { Primary = "#0d6efd", Deep = deep, Ink = ink, Accent = accent });

    [Fact]
    public void Build_WritesLightAndDarkRulesOfEachScheme()
    {
        var css = ThemeSchemeStylesheet.Build([Scheme("one"), Scheme("two")]);

        Assert.Contains("[data-cs-scheme=\"one\"],", css, StringComparison.Ordinal);
        Assert.Contains("[data-bs-theme=\"dark\"][data-cs-scheme=\"one\"],", css, StringComparison.Ordinal);
        Assert.Contains("[data-cs-scheme=\"two\"],", css, StringComparison.Ordinal);
        Assert.Contains(".cs-scheme-swatch[data-scheme=\"two\"]>span:nth-child(4)", css, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x\"]{}body{display:none}")]
    [InlineData("a b")]
    [InlineData("one\n")]
    [InlineData("")]
    [InlineData(null)]
    public void Build_LeavesOutASchemeWithAnUnsafeId(string id)
        => Assert.Empty(ThemeSchemeStylesheet.Build([Scheme(id)]));

    [Fact]
    public void Build_LeavesOutASchemeWithAnInvalidColor()
    {
        var scheme = Scheme("one");
        scheme.Primary = "red;}body{display:none";

        Assert.Empty(ThemeSchemeStylesheet.Build([scheme]));
    }

    [Fact]
    public void Build_KeepsAnInvalidFontOutOfTheStylesheet()
    {
        var scheme = Scheme("one");
        scheme.FontFamily = "Arial;}body{display:none";

        Assert.DoesNotContain("display:none", ThemeSchemeStylesheet.Build([scheme]), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_WritesTheContentWidthOnlyWhenTheSchemeHasOne()
    {
        var scheme = Scheme("one");

        Assert.DoesNotContain("--cs-content-width", ThemeSchemeStylesheet.Build([scheme]), StringComparison.Ordinal);

        scheme.ContentWidth = 1440;

        Assert.Contains("--cs-content-width:1440px;", ThemeSchemeStylesheet.Build([scheme]), StringComparison.Ordinal);
    }

    internal static ThemeScheme Scheme(string id, string name = null, int position = 0)
        => new()
        {
            ItemId = id,
            Name = name ?? id,
            Position = position,
            Primary = "#0d6efd",
            Deep = "#212529",
            Ink = "#212529",
            Accent = "#6ea8fe",
        };

    private static void AssertReadable(ThemeScheme scheme)
    {
        var palette = ThemeSchemePalette.Create(scheme);

        Assert.NotNull(palette);
        Assert.True(palette.OnPrimary.ContrastWith(palette.Light.Primary) >= 4.5, "Text on the primary color.");
        Assert.True(palette.OnPrimary.ContrastWith(palette.Dark.Primary) >= 4.5, "Text on the primary color in dark mode.");

        foreach (var colors in new[] { palette.Light, palette.Dark })
        {
            foreach (var primary in new[] { colors.Primary, colors.PrimaryHover, colors.PrimaryActive })
            {
                Assert.True(palette.OnPrimary.ContrastWith(primary) >= 4.5, $"Text {palette.OnPrimary} on the button {primary}.");
            }

            Assert.True(colors.PrimaryEmphasis.ContrastWith(colors.PrimarySubtle) >= 4.5, $"Highlighted text {colors.PrimaryEmphasis} on {colors.PrimarySubtle}.");
            Assert.True(colors.Text.ContrastWith(colors.PrimarySubtle) >= 4.5, $"Text {colors.Text} on what is selected, {colors.PrimarySubtle}.");
            Assert.True(colors.Muted.ContrastWith(colors.PrimarySubtle) >= 4.5, $"Muted text {colors.Muted} on what is selected, {colors.PrimarySubtle}.");

            foreach (var surface in new[] { colors.Page, colors.Surface, colors.Card })
            {
                Assert.True(colors.Text.ContrastWith(surface) >= 4.5, $"Text on {surface}.");
                Assert.True(colors.Muted.ContrastWith(surface) >= 4.5, $"Muted text on {surface}.");
                Assert.True(colors.Link.ContrastWith(surface) >= 4.5, $"Links on {surface}.");
                Assert.True(colors.Heading.ContrastWith(surface) >= 4.5, $"Headings on {surface}.");
            }

            foreach (var text in new[] { colors.Danger, colors.Success, colors.Warning, colors.Info, colors.Code, colors.Muted })
            {
                foreach (var surface in colors.Surfaces.Append(colors.SecondaryBackground))
                {
                    Assert.True(text.ContrastWith(surface) >= 4.5, $"{text} on {surface}.");
                }
            }

            Assert.True(colors.NavbarText.ContrastWith(colors.Navbar) >= 4.5, "The navigation bar.");
            Assert.True(colors.NavbarStrong.ContrastWith(colors.Navbar) >= 4.5, "The brand in the navigation bar.");
            Assert.True(colors.ControlBorder.ContrastWith(colors.Surface) >= 3, "The border of a field.");
        }
    }

    private static List<ThemeScheme> ReadBuiltInSchemes()
    {
        var path = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.Theming", "Migrations", "theme-schemes.recipe.json");
        using var recipe = JsonDocument.Parse(File.ReadAllText(path));

        return recipe.RootElement.GetProperty("steps")[0].GetProperty("Schemes").Deserialize<List<ThemeScheme>>();
    }
}
