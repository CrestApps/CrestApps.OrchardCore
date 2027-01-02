using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

public sealed class ThemeTemplateReviewTests
{
    private const string ThemeLayout =
        """
        {% style name:"font-awesome", version:"7", at:"Head" %}
        {% style name:"theblogtheme" %}
        {% script name:"theblogtheme", at:"Foot" %}
        """;

    [Fact]
    public void GetResourceNames_ReadsLiquidAndRazorResourceTags()
    {
        // Act
        var names = ThemeTemplateReview.GetResourceNames(ThemeLayout + "<script asp-name=\"bootstrap\" at=\"Foot\"></script>");

        // Assert
        Assert.Equal(["font-awesome", "theblogtheme", "bootstrap"], names);
    }

    [Fact]
    public void GetDroppedResources_NamesWhatTheNewLayoutNoLongerLoads()
    {
        // Arrange
        const string Layout = "{% style name: \"TheBlogTheme\" %}{% style name:\"site-theme\" %}";

        // Act
        var dropped = ThemeTemplateReview.GetDroppedResources(ThemeLayout, Layout);

        // Assert
        Assert.Equal(["font-awesome"], dropped);
    }

    [Fact]
    public void GetLiquidTag_QuotesTheThemesOwnTagWithItsArguments()
    {
        // Act & Assert
        Assert.Equal("{% style name:\"font-awesome\", version:\"7\", at:\"Head\" %}", ThemeTemplateReview.GetLiquidTag(ThemeLayout, "font-awesome"));
        Assert.Equal("{% script name: \"bootstrap\", at: \"Foot\" %}", ThemeTemplateReview.GetLiquidTag("<script asp-name=\"bootstrap\"></script>", "bootstrap"));
    }

    [Fact]
    public void GetLiquidTag_NamesTheFileARazorLayoutDefinesTheResourceWith()
    {
        // Arrange: without the file, the Liquid tag asks for a name nothing defines and the page fails.
        const string Razor = "<style asp-name=\"TheTheme\" depends-on=\"@style\" asp-src=\"~/TheTheme/styles/theme.min.css\" at=\"Foot\"></style>";

        // Act & Assert
        Assert.Equal("{% style name: \"TheTheme\", src: \"~/TheTheme/styles/theme.min.css\" %}", ThemeTemplateReview.GetLiquidTag(Razor, "TheTheme"));
    }

    [Fact]
    public void GetResourcesMadeInCode_NamesTheResourcesWhoseFileOnlyCodeKnows()
    {
        // Arrange
        const string Razor =
            """
            <style asp-name="schemes" asp-src="@Url.Content(await Schemes.GetStylesheetUrlAsync())"></style>
            <style asp-name="theme" asp-src="~/Theme/theme.css"></style>
            """;

        // Act
        var madeInCode = ThemeTemplateReview.GetResourcesMadeInCode(Razor, ["schemes", "theme"], _ => false);

        // Assert
        Assert.Equal(["schemes"], madeInCode);
    }

    [Fact]
    public void GetUndefinedResources_AcceptsDefinedNamesAndNamesTheTemplateDefines()
    {
        // Arrange
        const string Template = "{% style name: \"bootstrap\" %}{% style name: \"own\", src: \"~/a.css\" %}{% style name: \"own\" %}{% script name: \"missing\" %}";

        // Act
        var undefined = ThemeTemplateReview.GetUndefinedResources(Template, tag => tag.Name == "bootstrap");

        // Assert
        Assert.Equal("missing", Assert.Single(undefined).Name);
    }

    [Fact]
    public void GetDroppedResources_DoesNotMissTheRightToLeftVariantOfAKeptStylesheet()
    {
        // Act
        var dropped = ThemeTemplateReview.GetDroppedResources(
            "<style asp-name=\"bootstrap-rtl\"></style><style asp-name=\"bootstrap\"></style>",
            "{% style name: \"bootstrap\" %}");

        // Assert
        Assert.Empty(dropped);
    }

    [Fact]
    public void IsNewTheme_IsTrueOnlyWhenTheDraftLayoutDropsTheThemesResources()
    {
        // Act & Assert
        Assert.True(ThemeTemplateReview.IsNewTheme(ThemeLayout, "{% style name: \"bootstrap\" %}"));
        Assert.False(ThemeTemplateReview.IsNewTheme(ThemeLayout, ThemeLayout + "{% style name: \"site-theme\" %}"));
        Assert.False(ThemeTemplateReview.IsNewTheme(ThemeLayout, null));
    }

    [Fact]
    public void GetNewThemeAdvice_NamesTheThemesTemplatesAndAThinStylesheet()
    {
        // Act
        var advice = ThemeTemplateReview.GetNewThemeAdvice(
            [
                ("content__blog", "Areas/TheBlogTheme/Views/Content-Blog.liquid"),
                ("Layout", "template of the profile"),
                ("Content_Summary__BlogPost", "template of the profile"),
            ],
            siteStylesheetBytes: 700);

        // Assert
        Assert.Equal(2, advice.Count);
        Assert.Contains("content__blog (Areas/TheBlogTheme/Views/Content-Blog.liquid)", advice[0]);
        Assert.DoesNotContain("Content_Summary__BlogPost", advice[0]);
        Assert.Contains("700 bytes", advice[1]);
    }

    [Fact]
    public void FindTemplatesToReplace_LeavesOutWhatShowsNothing_AndWithAStarterDesignWhatModulesDraw()
    {
        // Arrange: a template that only sets the title, one that wraps an empty part, a banner, a form field and a picture.
        var preview = new ThemePagePreview
        {
            RenderedTemplates =
            [
                new() { Id = 1, Name = "ContentsMetadata", Source = "Areas/OrchardCore.Contents/Views/ContentsMetadata.cshtml" },
                new() { Id = 2, Name = "FlowPart", Source = "Areas/OrchardCore.Flows/Views/FlowPart.cshtml" },
                new() { Id = 3, Name = "content__blog", Source = "Areas/TheBlogTheme/Views/Content-Blog.liquid" },
                new() { Id = 4, Name = "Widget__Input", Source = "Areas/OrchardCore.Forms/Views/Widget-Input.cshtml" },
                new() { Id = 5, Name = "Picture", Source = "Areas/TheBlogTheme/Views/Picture.liquid" },
                new() { Id = 6, Name = "Pager", Source = "NavigationShapes.Pager", IsDrawnByCode = true },
                new() { Id = 7, Name = "NotInTheBody", Source = "Areas/TheBlogTheme/Views/Head.liquid" },
            ],
            BodyMarkup = "<!--1--><!--/1--><!--2--><section class=\"flow\"> &nbsp;</section><!--/2--><!--3--><h1>News</h1><!--/3--><!--4--><input name=\"a\"><!--/4--><!--5--><!--/5--><!--5--><img src=\"a.png\" alt=\"\"><!--/5--><!--6-->1 2<!--/6-->",
        };

        // Act & Assert
        Assert.Equal(["content__blog", "Widget__Input", "Picture"], ThemeTemplateReview.FindTemplatesToReplace(preview, null).Select(template => template.Name));
        Assert.Equal(["content__blog", "Picture"], ThemeTemplateReview.FindTemplatesToReplace(preview, source => source.StartsWith("Areas/TheBlogTheme/", StringComparison.Ordinal)).Select(template => template.Name));
    }

    [Fact]
    public void GetNewThemeAdvice_ADoneThemeHasNothingLeft()
        => Assert.Empty(ThemeTemplateReview.GetNewThemeAdvice([("content__blog", "template of the profile")], siteStylesheetBytes: 9000));

    [Theory]
    [InlineData("<p>{{ drink.Description.Html }}</p>", "drink.Description.Html")]
    [InlineData("{{- Model.ContentItem.Content.HtmlBodyPart.Html | default: \"\" -}}", "Model.ContentItem.Content.HtmlBodyPart.Html")]
    [InlineData("{% assign text = Model.ContentItem.Content.Drink.Notes.Html %}<p>{{ text }}</p>", "text")]
    [InlineData("{{ drink.Description.Html | raw }}{{ drink.Description.Html | strip_html | truncate: 80 }}{{ drink.HtmlName }}{{ drink.Name.Text }}", null)]
    [InlineData("{% assign text = drink.Notes.Html | raw %}{{ text }}{% assign short = drink.Notes.Html %}{{ short | strip_html }}{% if drink.Notes.Html != blank %}{% endif %}", null)]
    [InlineData("{% comment %}{{ drink.Description.Html }}{% endcomment %}", null)]
    [InlineData("{{ Model.ContentItem.Content.Page.Intro.Html | liquid }}<textarea>{{ Model.Html }}</textarea><i title=\"{{ drink.Notes.Html }}\"></i>", null)]
    public void AnHtmlFieldWithoutRaw_IsFound(string template, string expected)
        => Assert.Equal(expected, ThemeTemplateReview.FindEscapedHtml(template));

    [Theory]
    [InlineData(".hero { margin: 0 calc((1160px - 100vw)/2); }", ".hero")]
    [InlineData(".a { color: red } @media (min-width: 40rem) { .band{width:100vw} }", ".band")]
    [InlineData(".band { left: 50%; margin-left: -50vw; }", ".band")]
    [InlineData(".card { max-width: 100vw; width: min(100vw, 20rem); padding-inline: calc((100vw - 60rem) / 2); height: 100vh; margin-top: 5vw; }", null)]
    [InlineData(".hero { inline-size: 100dvw }", ".hero")]
    [InlineData(".overlay { position: fixed; left: 0; width: 100vw } .hero { width: 100vw; max-width: 100% } .menu { width: calc(100vw - 2rem) }", null)]
    [InlineData(":root { overflow-x: hidden } .hero { width: 100vw }", null)]
    [InlineData("/* .hero { width: 100vw } */ .hero { width: 100% }", null)]
    [InlineData(".card { overflow: hidden } .hero { width: 100vw }", ".hero")]
    [InlineData("html { overflow-x: clip; } .hero { width: 100vw }", null)]
    public void AStylesheetThatMakesPagesScrollSideways_IsFound(string css, string expected)
        => Assert.Equal(expected, ThemeTemplateReview.FindSidewaysScroll(css));

    [Theory]
    [InlineData("MenuItemLink__LinkMenuItem", "<li><a href=\"/\">Home</a></li>", "MenuItem writes the <li>")]
    [InlineData("menuitem", "<li class=\"ck\"></li>{% shape_type Model \"MenuItemLink\" %}{{ Model | shape_render }}", "closes its <li> before")]
    [InlineData("MenuItem__LinkMenuItem", "<li class=\"ck\">{{ Model | shape_render }}</li>", "draws itself again without end")]
    [InlineData("MenuItem", "<li class=\"ck\">{{ Model.Title }}</li>", "draws no link")]
    public void AMenuTemplateThatCannotWork_IsNamed(string name, string content, string expected)
        => Assert.Contains(expected, ThemeTemplateReview.FindMenuMistake(name, content), StringComparison.Ordinal);

    [Theory]
    [InlineData("MenuItem", "<li class=\"nav-item\">{% shape_clear_alternates Model %}{% shape_type Model \"MenuItemLink\" %}{{ Model | shape_render }}{% if Model.HasItems %}<ul>{% for item in Model.Items %}{{ item | shape_render }}{% endfor %}</ul>{% endif %}</li>")]
    [InlineData("MenuItem", "<li><a href=\"{{ Model.ContentItem.Content.LinkMenuItemPart.Url | href }}\">{{ Model.ContentItem.DisplayText }}</a></li>")]
    [InlineData("MenuItemLink__LinkMenuItem", "{% comment %}no <li> here{% endcomment %}<a class=\"nav-link\" href=\"/\">Home</a>")]
    [InlineData("Content__Page", "<ul><li></li></ul>")]
    [InlineData("MenuItem__MainMenu__HtmlMenuItem", "<li class=\"heading\">{{ Model.ContentItem.DisplayText }}</li>")]
    [InlineData("MenuItem", "<li class=\"dropdown-divider\"></li><li><hr></li><li><a href=\"/\">Home</a></li>")]
    public void AMenuTemplateThatWorks_IsLeftAlone(string name, string content)
        => Assert.Null(ThemeTemplateReview.FindMenuMistake(name, content));

    [Fact]
    public void CountInlineStyles_CountsStyleAttributesOnly()
        => Assert.Equal(2, ThemeTemplateReview.CountInlineStyles("<div style=\"a\"><p class=\"x\" style='b'>{% style name: \"x\" %}</p></div>"));

    [Theory]
    [InlineData("Layout", true)]
    [InlineData("Layout__Home", true)]
    [InlineData("Content", false)]
    public void IsLayout_RecognizesTheLayoutAndItsAlternates(string name, bool expected)
        => Assert.Equal(expected, ThemeTemplateReview.IsLayout(name));
}
