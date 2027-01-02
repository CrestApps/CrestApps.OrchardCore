using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.TaxBandits.Models;
using Json.Schema;

namespace CrestApps.OrchardCore.TaxBandits.Recipes;

/// <summary>
/// Describes <see cref="TaxBanditsSettings"/> in the Settings recipe step.
/// </summary>
internal sealed class TaxBanditsSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name
        => nameof(TaxBanditsSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The TaxBandits account federal payroll returns are filed with. The secrets are never here: create them with the Secrets step and name them.")
            .Properties(
                (nameof(TaxBanditsSettings.Live), Keys("The keys of the live console, which file returns.")),
                (nameof(TaxBanditsSettings.Sandbox), Keys("The keys of the sandbox console, which take test submissions.")))
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Keys(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description(description)
            .Properties(
                (nameof(TaxBanditsKeySet.ClientId), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The client ID.")),
                (nameof(TaxBanditsKeySet.ClientSecretSecretName), SecretName("TaxBandits client secret")),
                (nameof(TaxBanditsKeySet.UserTokenSecretName), SecretName("TaxBandits user token")))
            .AdditionalProperties(true);
}
