using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using CrestApps.OrchardCore.Theming.Core.Schemes;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class StarterDesignValuesTests
{
    private static readonly IReadOnlyDictionary<string, string> _types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Drink"] = "Drink", ["Gig"] = "Gig <b>" };

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("{{ Site.SiteName }}")]
    [InlineData("{% script src: \"x\" %}")]
    [InlineData("\" onmouseover=\"alert(1)")]
    [InlineData("' | raw }}")]
    [InlineData("[[accent]] [[#sections]]")]
    [InlineData("</style>")]
    public void Render_AText_WritesItAsTextOnly(string text)
    {
        // Act
        var values = Create(new() { ["heading"] = text });
        var markup = values.Render("<h1 title=\"[[heading]]\">[[heading]]</h1>", isStylesheet: false);

        // Assert
        Assert.Empty(values.Errors);
        var written = markup["<h1 title=\"".Length..^"</h1>".Length];
        Assert.Equal(1, written.Count(character => character == '"'));
        Assert.Equal(1, written.Count(character => character == '>'));
        Assert.DoesNotContain(written, character => character is '<' or '{' or '}' or '\'' or '[' or ']');
        Assert.Equal(text, System.Net.WebUtility.HtmlDecode(written[..written.IndexOf('"', StringComparison.Ordinal)]));
        Assert.Equal(text, values.Settings.Values["heading"]);
    }

    [Fact]
    public void Render_ATextOfMoreLines_KeepsTheLines()
    {
        // Act
        var values = Create(new() { ["hours"] = "Monday, 7 to 6\r\n<Sunday>" });

        // Assert
        Assert.Equal("Monday, 7 to 6<br>&lt;Sunday&gt;", values.Render("[[hours]]", isStylesheet: false));
    }

    [Fact]
    public void Render_ATextInAStylesheet_IsRefused()
    {
        var values = Create(new() { ["heading"] = "red; } body { display: none" });

        Assert.Throws<InvalidOperationException>(() => values.Render("a { color: [[heading]]; }", isStylesheet: true));
    }

    [Theory]
    [InlineData("accent", "red; } body { display: none")]
    [InlineData("accent", "url(https://example.com/x.png)")]
    [InlineData("accent", "#12345")]
    [InlineData("accent", "#12345678")]
    [InlineData("font", "Comic Sans; } body {")]
    [InlineData("link", "javascript:alert(1)")]
    [InlineData("link", "JaVaScRiPt:alert(1)")]
    [InlineData("link", "data:text/html,x")]
    [InlineData("link", "//evil.example.com")]
    [InlineData("link", "/\\evil.example.com")]
    [InlineData("link", "/menu\" onclick=\"x")]
    [InlineData("link", "/menu{{ x }}")]
    [InlineData("link", "/a b")]
    [InlineData("link", "menu")]
    [InlineData("image", "../appsettings.json")]
    [InlineData("image", "a/../../b.png")]
    [InlineData("image", "https://example.com/a.png")]
    [InlineData("image", "shop.pdf")]
    [InlineData("image", "shop{{ x }}.jpg")]
    [InlineData("image", "shop.jpg\" onerror=\"x")]
    [InlineData("email", "hello@example.com?bcc=a@b.co")]
    [InlineData("email", "hello")]
    [InlineData("phone", "call me")]
    [InlineData("flag", "perhaps")]
    [InlineData("nothing", "x")]
    public void Create_AValueThatIsNoneOfItsKind_IsRefused(string name, string value)
    {
        Assert.Single(Create(new() { [name] = value }).Errors);
    }

    [Theory]
    [InlineData("link", "~/menu#drinks")]
    [InlineData("link", "/menu?day=friday&seats=2")]
    [InlineData("link", "#hours")]
    [InlineData("link", "https://tickets.example.com/a,b;c")]
    [InlineData("link", "mailto:hello@example.com")]
    [InlineData("link", "tel:+15550100199")]
    [InlineData("link", "/größe")]
    [InlineData("image", "banners/Front of shop.JPG")]
    [InlineData("image", "logos/logo (1), final & \u00fcber.png")]
    [InlineData("image", "logo.svg")]
    [InlineData("email", "hello+shop@example.co.uk")]
    [InlineData("phone", "+1 (555) 010-0199")]
    [InlineData("flag", "True")]
    [InlineData("accent", "#abc")]
    [InlineData("font", "Oldstyle")]
    public void Create_AValueOfItsKind_IsTaken(string name, string value)
    {
        Assert.Empty(Create(new() { [name] = value }).Errors);
    }

    // Only ~/ gets the prefix of a site that has one.
    [Theory]
    [InlineData("/menu", "~/menu")]
    [InlineData("~/menu", "~/menu")]
    [InlineData("https://example.com/menu", "https://example.com/menu")]
    public void Create_APathOfTheSite_AlsoWorksWithAPrefix(string value, string expected)
        => Assert.Equal(expected, Create(new Dictionary<string, string> { ["link"] = value }).Settings.Values["link"]);

    [Fact]
    public void Create_ATextThatIsTooLong_IsRefused()
    {
        Assert.Contains("300", Assert.Single(Create(new() { ["heading"] = new string('a', 301) }).Errors).Message);
    }

    [Fact]
    public void Create_AColorThatCannotBeRead_IsCorrectedAndSaid()
    {
        // Act
        var values = Create(new() { ["background"] = "#ffffff", ["text"] = "#eeeeee", ["accent"] = "#ffd23f" });

        // Assert
        Assert.Empty(values.Errors);
        Assert.Equal(2, values.Notes.Count);
        Assert.Contains(values.Notes, note => note.Contains("#ffd23f", StringComparison.OrdinalIgnoreCase) && note.Contains("#ffffff", StringComparison.OrdinalIgnoreCase));
        Assert.All(["text", "accent"], name =>
        {
            var color = ThemeColor.Parse(values.Settings.Values[name]);

            Assert.True(color.ContrastWith(ThemeColor.White) >= 4.5);
            Assert.Contains(values.Notes, note => note.Contains(color.ToHex(), StringComparison.OrdinalIgnoreCase));
        });
    }

    // Any color works as a background: what is written on it can always be read.
    [Fact]
    public void Create_AnyColors_CanBeRead()
    {
        var random = new Random(7);

        for (var i = 0; i < 500; i++)
        {
            // Arrange
            var values = Create(new() { ["background"] = Next(), ["text"] = Next(), ["accent"] = Next(), ["band"] = Next() });

            // Assert
            Assert.Empty(values.Errors);
            AssertReadable("[[text]]", "[[background]]");
            AssertReadable("[[text]]", "[[background.surface]]");
            AssertReadable("[[text.muted]]", "[[background]]");
            AssertReadable("[[text.muted]]", "[[background.surface]]");
            AssertReadable("[[accent]]", "[[background]]");
            AssertReadable("[[accent.on]]", "[[accent]]");
            AssertReadable("[[accent.on]]", "[[accent.hover]]");
            AssertReadable("[[band.on]]", "[[band]]");
            AssertReadable("[[band.muted]]", "[[band]]");

            void AssertReadable(string color, string background)
            {
                var contrast = ThemeColor.Parse(values.Render(color, isStylesheet: true)).ContrastWith(ThemeColor.Parse(values.Render(background, isStylesheet: true)));

                Assert.True(contrast >= 4.5, $"{color} on {background} is {contrast:0.00} for {string.Join(", ", values.Settings.Values)}.");
            }
        }

        string Next() => $"#{random.Next(0x1000000):x6}";
    }

    [Fact]
    public void Render_Sections_RepeatsThePartForEach()
    {
        // Act
        var values = Create([], new ThemeStarterDesignSection { ContentType = "drink", Heading = "\"Drinks\"" }, new ThemeStarterDesignSection { ContentType = "Gig", Show = ThemeStarterDesignSectionOrder.Upcoming, Count = 3 });
        var markup = values.Render("[[#sections]]([[section.number]] [[section.type]] [[section.count]] [[section.show]] [[section.heading]][[^section.heading]][[section.typeName]][[/section.heading]])[[/sections]][[^sections]]none[[/sections]]", isStylesheet: false);

        // Assert
        Assert.Empty(values.Errors);
        Assert.Equal("(1 Drink 6 Newest &quot;Drinks&quot;)(2 Gig 3 Upcoming Gig &lt;b&gt;)", markup);
        Assert.Equal("none", Create([]).Render("[[#sections]]x[[/sections]][[^sections]]none[[/sections]]", isStylesheet: false));
    }

    [Fact]
    public void Create_ASectionThatCannotBe_IsRefused()
    {
        Assert.Contains("Drink, Gig", Assert.Single(Create([], new ThemeStarterDesignSection { ContentType = "User\" | raw }}" }).Errors).Message);
        Assert.Contains("12", Assert.Single(Create([], new ThemeStarterDesignSection { ContentType = "Gig", Count = 500 }).Errors).Message);
        Assert.Contains("2", Assert.Single(Create([], new ThemeStarterDesignSection { ContentType = "Gig" }, new ThemeStarterDesignSection { ContentType = "Gig" }, new ThemeStarterDesignSection { ContentType = "Gig" }).Errors).Message);
    }

    [Theory]
    [InlineData("[[missing]]")]
    [InlineData("[[#missing]]x[[/missing]]")]
    [InlineData("[[#heading]]x")]
    [InlineData("x[[/heading]]")]
    [InlineData("[[#heading]][[#hours]]x[[/heading]][[/hours]]")]
    [InlineData("[[#heading]][[missing]][[/heading]]", true)]
    public void Render_AFileThatIsWrong_Throws(string source, bool isGiven = false)
    {
        var values = Create(isGiven ? new() { ["heading"] = "x" } : []);

        Assert.Throws<InvalidOperationException>(() => values.Render(source, isStylesheet: false));
    }

    // The designs that come with the module: every parameter is used, whatever is given and whatever is left empty.
    [Fact]
    public async Task ShippedDesigns_UseEveryParameter_AndRenderWithAndWithoutValues()
    {
        var designs = await ShippedDesigns.ReadAsync();

        Assert.Equal(["hearth", "marquee", "meridian"], designs.Select(design => design.Name).Order(StringComparer.Ordinal));

        foreach (var design in designs)
        {
            // Arrange
            var files = design.Templates.Values.Concat(design.Stylesheets.Values).ToArray();
            var given = design.Parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Type switch
            {
                ThemeStarterDesignParameterType.Color => parameter.Default,
                ThemeStarterDesignParameterType.Font => "slab",
                ThemeStarterDesignParameterType.Link => "~/x",
                ThemeStarterDesignParameterType.Image => "x.png",
                ThemeStarterDesignParameterType.Email => "a@example.com",
                ThemeStarterDesignParameterType.Phone => "555 0100",
                ThemeStarterDesignParameterType.Boolean => "true",
                _ => "Given",
            });

            // Assert
            Assert.All(design.Parameters, parameter =>
            {
                Assert.Contains(files, file => file.Contains($"[[{parameter.Name}]]", StringComparison.Ordinal) || file.Contains($"[[#{parameter.Name}]]", StringComparison.Ordinal));
                Assert.False(string.IsNullOrEmpty(parameter.Label));
            });

            foreach (var values in new[] { Create(design, [], []), Create(design, given, [new ThemeStarterDesignSection { ContentType = "Drink" }]) })
            {
                Assert.Empty(values.Errors);
                Assert.Empty(values.Notes);
                Assert.All(design.Templates.Values, file => Assert.DoesNotContain("[[", values.Render(file, isStylesheet: false), StringComparison.Ordinal));
                Assert.All(design.Stylesheets.Values, file =>
                {
                    var css = values.Render(file, isStylesheet: true);

                    Assert.DoesNotContain("[[", css, StringComparison.Ordinal);
                    Assert.DoesNotContain("url(", css, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("@import", css, StringComparison.OrdinalIgnoreCase);
                });
            }

            Assert.All(design.Templates.Values, file => Assert.DoesNotContain("://", file, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("Address: 214 Alder Street", "214 Alder Street")]
    [InlineData("Our address: 214 Alder Street", "214 Alder Street")]
    [InlineData("Hours: Opening hours: 7am to 6pm", "7am to 6pm")]
    [InlineData("Every day: 7am to 6pm", "Every day: 7am to 6pm")]
    [InlineData("Address Lane 5", "Address Lane 5")]
    public void Create_AContactDetailWithItsLabel_KeepsTheDetailOnly(string value, string expected)
    {
        // Arrange
        var design = CreateDesign();
        design.Parameters.Single(parameter => parameter.Name == "hours").MustBeAnswered = true;

        // Act
        var values = Create(design, new() { ["hours"] = value, ["heading"] = value }, []);

        // Assert: a heading may say what it likes.
        Assert.Equal(expected, values.Settings.Values["hours"]);
        Assert.Equal(value, values.Settings.Values["heading"]);
    }

    private static StarterDesignValues Create(Dictionary<string, string> given, params ThemeStarterDesignSection[] sections)
        => Create(CreateDesign(), given, sections);

    private static StarterDesignValues Create(ThemeStarterDesign design, Dictionary<string, string> given, ThemeStarterDesignSection[] sections)
        => StarterDesignValues.Create(design, given, sections, _types, ThemeDesignHarness.Localizer<StarterDesignValuesTests>());

    private static ThemeStarterDesign CreateDesign()
        => new()
        {
            Name = "test",
            DisplayName = "Test",
            MaxSections = 2,
            Parameters =
            [
                Parameter("text", ThemeStarterDesignParameterType.Color, "#111111", "background"),
                Parameter("accent", ThemeStarterDesignParameterType.Color, "#0b5c7a", "background"),
                Parameter("background", ThemeStarterDesignParameterType.Color, "#ffffff"),
                Parameter("band", ThemeStarterDesignParameterType.Color, "#0e1f33"),
                Parameter("font", ThemeStarterDesignParameterType.Font, "system"),
                Parameter("heading", ThemeStarterDesignParameterType.Text),
                Parameter("hours", ThemeStarterDesignParameterType.MultilineText),
                Parameter("link", ThemeStarterDesignParameterType.Link),
                Parameter("image", ThemeStarterDesignParameterType.Image),
                Parameter("email", ThemeStarterDesignParameterType.Email),
                Parameter("phone", ThemeStarterDesignParameterType.Phone),
                Parameter("flag", ThemeStarterDesignParameterType.Boolean, "false"),
            ],
        };

    private static ThemeStarterDesignParameter Parameter(string name, ThemeStarterDesignParameterType type, string value = null, params string[] readOn)
        => new() { Name = name, Label = name, Type = type, Default = value, ReadOn = [.. readOn] };
}
