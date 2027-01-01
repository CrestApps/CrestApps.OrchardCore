using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeLayoutZonesTests
{
    [Theory]
    [InlineData("{% render_section \"Footer\", required: false %}", "Footer", true)]
    [InlineData("{% zone 'Footer' %}", "footer", true)]
    [InlineData("<zone name=\"Footer\" />", "Footer", true)]
    [InlineData("@await RenderSectionAsync(\"Footer\", required: false)", "Footer", true)]
    [InlineData("{{ Model.Footer | shape_render }}", "Footer", true)]
    [InlineData("@await DisplayAsync(ThemeLayout.Footer)", "Footer", true)]
    [InlineData("{{ Model.Footer | shape_render }}", "Foot", false)]
    [InlineData("<h2>{{ \"Menu\" | t }}</h2>", "Menu", false)]
    [InlineData("<h2>@T[\"Menu\"]</h2>", "Menu", false)]
    [InlineData("<nav class=\"menu\" aria-label=\"Menu\"></nav>", "Menu", false)]
    [InlineData("<footer>Footer</footer>", "Footer", false)]
    [InlineData(null, "Footer", false)]
    public void IsNamedIn_KnowsAZoneFromAWordOfThePage(string layout, string zone, bool expected)
        => Assert.Equal(expected, ThemeLayoutZones.IsNamedIn(layout, zone));

    [Theory]
    [InlineData("{% render_section \"Header\" %}", true)]
    [InlineData("{% include \"Parts__Footer\" %}", false)]
    [InlineData("<partial name=\"_Footer\" />", false)]
    [InlineData("@await Html.PartialAsync(\"_Footer\")", false)]
    [InlineData(null, false)]
    public void IsComplete_KnowsALayoutThatLeavesAPartToAnotherFile(string layout, bool expected)
        => Assert.Equal(expected, ThemeLayoutZones.IsComplete(layout));
}
