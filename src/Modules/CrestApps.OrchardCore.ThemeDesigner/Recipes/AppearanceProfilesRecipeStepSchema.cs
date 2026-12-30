using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.ThemeDesigner.Recipes;

/// <summary>
/// Describes the "AppearanceProfiles" recipe step to CrestApps Recipes.
/// </summary>
internal sealed class AppearanceProfilesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => ThemeDesignerConstants.RecipeStepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(ThemeDesignerConstants.RecipeStepName).Description("Recipe step discriminator. Must be 'AppearanceProfiles'.")),
                ("Layers", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The name widgets refer to, such as Every page.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the layer is for.")),
                            ("LayerRule", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).AdditionalProperties(true).Description("The Conditions that must all be met for the widgets of the layer to show, each with its $type, as Orchard Core exports the layers of a site.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The layers the widgets of the profiles are in. Those the site doesn't have are added; one it has by the same name stays as it is. They need the Theme Designer Layers feature.")),
                ("Profiles", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ProfileId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The profile's 26-character id; omit it to match by name, or to create a new one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The unique name, such as Standard or Holiday.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the profile is for.")),
                            ("Publish", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether visitors see this profile once it is imported. False by default. At most one profile is published.")),
                            ("Items", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .Items(GetItemSchema())
                                .Description("Everything the profile holds. Items it had before that aren't listed are taken out of it.")),
                            (nameof(ThemeProfile.StarterDesign), new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).AdditionalProperties(true).Description("The starter design the profile was made from and the values it was applied with, as an export writes them. It only lets a person apply the design again with other values; the Items are what the profile looks like.")))
                        .Required("Name", "Items")
                        .AdditionalProperties(true))
                    .Description("The profiles to create or update.")))
            .Required("name", "Profiles")
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchemaBuilder GetItemSchema()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The item's 26-character id; omit it to match by kind and name, or to create a new one.")),
                ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Examples(ThemeProfileItemKinds.SiteTemplate, ThemeProfileItemKinds.AdminTemplate, ThemeProfileItemKinds.Stylesheet, ThemeProfileItemKinds.Script, ThemeProfileItemKinds.Widget).Description("What the item is.")),
                ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The shape a template renders, such as Layout or Content__BlogPost, or the name of a stylesheet, script or widget.")),
                ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the item is for.")),
                ("Hidden", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("True to leave out the template, stylesheet or script of this name that the site has of its own, instead of replacing it.")),
                ("Content", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The Liquid of a template.")),
                ("Resource", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).AdditionalProperties(true).Description("The content and settings of a stylesheet or script, as in the 'SiteResources' step.")),
                ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).AdditionalProperties(true).Description("What a widget holds, which needs the Theme Designer Layers feature: Layer, the name of a layer of the site or of this step's Layers, Zone, Position, ShowName and ContentItem.")))
            .Required("Kind", "Name")
            .AdditionalProperties(true);
}
