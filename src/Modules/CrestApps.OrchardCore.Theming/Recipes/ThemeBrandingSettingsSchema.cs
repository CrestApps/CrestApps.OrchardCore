using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Theming.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Theming.Recipes;

/// <summary>
/// Describes the <see cref="ThemeBrandingSettings"/> site settings to CrestApps Recipes.
/// </summary>
internal sealed class ThemeBrandingSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(ThemeBrandingSettings);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The logo and the site name in the header of a front-end theme built on Theming, such as the CrestApps theme.")
            .Properties(
                (nameof(ThemeBrandingSettings.ShowSiteName), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether the site's name is shown. The default is true. It is always shown while there is no logo to show.")),
                (nameof(ThemeBrandingSettings.ShowLogo), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Description("Whether the logo is shown. The default is true.")),
                (nameof(ThemeBrandingSettings.LogoPath), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The path of the logo in the media library, such as images/logo.png.")),
                (nameof(ThemeBrandingSettings.DarkLogoPath), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The path of the logo for dark mode in the media library. When only one of the two logos is set, it is shown in both modes.")))
            .AdditionalProperties(true);
}
