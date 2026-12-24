using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "AdminSchemes" recipe step, which adds or replaces the color schemes of The Admin Theme.
/// </summary>
public sealed class AdminSchemesRecipeStep : RecipeStepSchemaBase
{
    private const string _colorPattern = "^#[0-9A-Fa-f]{6}$";

    /// <inheritdoc />
    public override string Name => "AdminSchemes";

    /// <inheritdoc />
    protected override JsonSchema CreateSchema()
    {
        var scheme = RecipeStepSchemaBuilders.Object(
            [
                ("ItemId", RecipeStepSchemaBuilders.String().MaxLength(64).Pattern("^[a-z][a-z0-9-]*$").Description("The identifier of the scheme: a lowercase letter, then lowercase letters, digits and dashes. A stored scheme with this identifier is replaced. When omitted, a new scheme is added.")),
                ("Name", RecipeStepSchemaBuilders.String().MinLength(1).Description("The name of the scheme shown to users.")),
                ("Position", RecipeStepSchemaBuilders.Integer().Description("The place of the scheme in the pickers, lowest first. When omitted, the scheme comes last.")),
                ("Primary", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of actions, links and the current page, as '#rrggbb'.")),
                ("Deep", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of headings and of the top of the menu, as '#rrggbb'.")),
                ("Ink", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of the bottom of the menu, the darkest surface, as '#rrggbb'.")),
                ("Accent", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of links and highlights on dark surfaces, as '#rrggbb'.")),
                ("LightMenu", RecipeStepSchemaBuilders.Boolean().Description("Whether the menu is light gray with dark text instead of dark with the colors of the scheme.")),
                ("HorizontalFormLayout", RecipeStepSchemaBuilders.Boolean().Description("Whether the label of a field is beside its editor instead of above it, on screens at least as wide as a tablet.")),
                ("ContentWidth", RecipeStepSchemaBuilders.Integer().Minimum(960).Maximum(2560).Description("The maximum width of the content of the admin, in pixels, from 960 to 2560. When omitted, the content takes the whole width.")),
                ("Hue", RecipeStepSchemaBuilders.Number().Minimum(0).Maximum(360).Description("The hue of the page, the borders and the dark mode surfaces, from 0 to 360. When omitted, the hue of the deep color.")),
                ("Saturation", RecipeStepSchemaBuilders.Number().Minimum(0).Maximum(1).Description("How saturated the page, the borders and the dark mode surfaces are, from 0 (gray) to 1. When omitted, it comes from the deep color.")),
                ("OnPrimary", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of text on the primary color, as '#rrggbb'. When omitted, white, or dark on a light primary color.")),
                ("Page", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of the page in light mode, as '#rrggbb'. When omitted, a pale tone of the hue.")),
                ("Toolbar", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of the toolbar of lists, as '#rrggbb'. When omitted, the primary color.")),
                ("Tint", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of both ends of the page gradient in light mode, as '#rrggbb'.")),
                ("TintDark", RecipeStepSchemaBuilders.String().Pattern(_colorPattern).Description("The color of both ends of the page gradient in dark mode, as '#rrggbb'.")),
                ("FontFamily", RecipeStepSchemaBuilders.String().Description("The font of the body: the name of a font of the theme, such as 'lato', 'system' for the system font, or font families separated by commas, such as 'Georgia, serif'.")),
                ("HeadingFontFamily", RecipeStepSchemaBuilders.String().Description("The font of the headings, written like FontFamily. When omitted, the font of the body.")),
                ("FontScale", RecipeStepSchemaBuilders.Number().Minimum(0.875m).Maximum(1.125m).Description("The scale of the base font size, from 0.875 (14 pixels) to 1.125 (18 pixels). When omitted, 1.")),
                ("RadiusScale", RecipeStepSchemaBuilders.Number().Minimum(0).Maximum(1.5m).Description("The scale of the corner radii, from 0 (square) to 1.5 (round). When omitted, 1.")),
                ("Density", RecipeStepSchemaBuilders.Number().Minimum(0.75m).Maximum(1.25m).Description("The scale of the spacing of controls and lists, from 0.75 (compact) to 1.25 (comfortable). When omitted, 1.")),
            ],
            ["Name", "Primary", "Deep", "Ink", "Accent"]);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("Schemes", RecipeStepSchemaBuilders.Array(scheme).Description("The schemes to add or replace.")),
                ("DefaultSchemeId", RecipeStepSchemaBuilders.Nullable(RecipeStepSchemaBuilders.String()).Description("The identifier of the scheme that becomes the default scheme of the site. It must be one of the stored schemes, or of 'Schemes'.")),
            ]);
    }
}
