using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Payroll.Recipes;

/// <summary>
/// Describes the agencies' file schemas in site settings.
/// </summary>
internal sealed class AgencyXmlSchemaSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(AgencyXmlSchemaSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The XML schema files the site was given to check the T4 and record of employment files with.")
            .Properties(
                (nameof(AgencyXmlSchemaSettings.Schemas), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Description("The files of each kind: T4 or ROE.")
                    .AdditionalProperties(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Array)
                        .Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties(
                            (nameof(AgencyXmlSchemaFile.Name), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The file name, such as PayrollExtractXmlV2.xsd.")),
                            (nameof(AgencyXmlSchemaFile.Content), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The content of the .xsd file.")))))))
            .AdditionalProperties(true);
}
