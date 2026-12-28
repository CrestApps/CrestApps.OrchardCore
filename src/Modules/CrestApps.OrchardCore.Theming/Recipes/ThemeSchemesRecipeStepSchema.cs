using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using CrestApps.OrchardCore.Theming.Deployments;
using CrestApps.OrchardCore.Theming.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Theming.Recipes;

/// <summary>
/// Describes the "ThemeSchemes" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class ThemeSchemesRecipeStepSchema : IRecipeStep
{
    private const string ColorPattern = "^#[0-9A-Fa-f]{6}$";

    private JsonSchema _cached;

    public string Name => ThemeSchemesDeploymentStep.StepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(ThemeSchemesDeploymentStep.StepName).Description("Recipe step discriminator. Must be 'ThemeSchemes'.")),
                (ThemeSchemesDeploymentStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(ThemeScheme.ItemId), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The scheme's 26-character id. Without one, a scheme with the same name is updated, or a new one is added.")),
                            (nameof(ThemeScheme.Name), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The name visitors see in the scheme picker. It is unique.")),
                            (nameof(ThemeScheme.Position), new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The place of the scheme in the picker, lowest first.")),
                            (nameof(ThemeScheme.IsDefault), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether pages use the scheme until a visitor picks another. One scheme is the default; setting another one clears it.")),
                            (nameof(ThemeScheme.Primary), Color("The color of buttons and links.")),
                            (nameof(ThemeScheme.Deep), Color("The color of the navigation bar and headings.")),
                            (nameof(ThemeScheme.Ink), Color("The darkest color, which others are darkened toward when text would be too faint.")),
                            (nameof(ThemeScheme.Accent), Color("The color of links in dark mode.")),
                            (nameof(ThemeScheme.LightNavbar), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the navigation bar is light in light mode.")),
                            (nameof(ThemeScheme.Hue), Number(0, 360, "The hue of the page, borders and dark surfaces. The deep color's when null.")),
                            (nameof(ThemeScheme.Saturation), Number(0, 1, "How colorful those surfaces are, from 0 (gray) to 1.")),
                            (nameof(ThemeScheme.OnPrimary), OptionalColor("The color of text on the primary color. Picked for its contrast when null.")),
                            (nameof(ThemeScheme.Page), OptionalColor("The color of the page in light mode, which must be light.")),
                            (nameof(ThemeScheme.Tint), OptionalColor("The tint of the page's gradient in light mode. No gradient when null.")),
                            (nameof(ThemeScheme.TintDark), OptionalColor("The tint of the page's gradient in dark mode. No gradient when null.")),
                            (nameof(ThemeScheme.FontFamily), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The font of the text: one or more names separated by commas. The visitor's system font when null.")),
                            (nameof(ThemeScheme.HeadingFontFamily), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The font of headings. The font of the text when null.")),
                            (nameof(ThemeScheme.FontScale), Number(ThemeTypography.MinFontScale, ThemeTypography.MaxFontScale, "The size of the text, where 1 is 16 pixels.")),
                            (nameof(ThemeScheme.RadiusScale), Number(ThemeTypography.MinRadiusScale, ThemeTypography.MaxRadiusScale, "How round corners are, where 0 is square and 1 is Bootstrap's own.")),
                            (nameof(ThemeScheme.Density), Number(ThemeTypography.MinDensity, ThemeTypography.MaxDensity, "How much space controls, lists and tables take, where 1 is Bootstrap's own.")),
                            (nameof(ThemeScheme.ContentWidth), Number(ThemeTypography.MinContentWidth, ThemeTypography.MaxContentWidth, "The maximum width of the content in pixels, on a large screen.")))
                        .Required(nameof(ThemeScheme.Name), nameof(ThemeScheme.Primary), nameof(ThemeScheme.Deep), nameof(ThemeScheme.Ink), nameof(ThemeScheme.Accent))
                        .AdditionalProperties(true))
                    .Description("The color schemes to add or update.")))
            .Required("name", ThemeSchemesDeploymentStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder Color(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern(ColorPattern).Description($"{description} Written #RRGGBB.");

    private static JsonSchemaBuilder OptionalColor(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Pattern(ColorPattern).Description($"{description} Written #RRGGBB.");

    private static JsonSchemaBuilder Number(double min, double max, string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Minimum((decimal)min).Maximum((decimal)max).Description(description);
}
