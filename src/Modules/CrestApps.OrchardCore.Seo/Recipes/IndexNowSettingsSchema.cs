using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Seo.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.Seo.Recipes;

/// <summary>
/// Describes the <c>IndexNowSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class IndexNowSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(IndexNowSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Whether the addresses of pages that are published, unpublished or removed are sent to the IndexNow search engines.")
            .Properties(
                (nameof(IndexNowSettings.Enabled), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(false).Description("Whether changed pages are sent.")),
                (nameof(IndexNowSettings.Key), new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[A-Za-z0-9-]{8,128}$").Description("The site's key, served at /{key}.txt. Public by design.")),
                (nameof(IndexNowSettings.Endpoint), new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Uri).Default(IndexNowSettings.DefaultEndpoint).Description("The HTTPS endpoint the addresses are sent to.")))
            .AdditionalProperties(true);
}
