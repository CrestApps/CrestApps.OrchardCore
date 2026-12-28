using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Recipes;

internal sealed class AccountingMappingsRecipeStep : CatalogRecipeStep<AccountingMapping>
{
    public const string EntriesName = "Mappings";

    private readonly IAccountingMappingManager _manager;

    public AccountingMappingsRecipeStep(IAccountingMappingManager manager)
        : base(AccountingSyncConstants.RecipeSteps.Mappings, EntriesName, manager)
    {
        _manager = manager;
    }

    protected override async ValueTask<AccountingMapping> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await _manager.FindByIdAsync(id) is { } mapping)
        {
            return mapping;
        }

        return await _manager.FindAsync(
            Text(data, nameof(AccountingMapping.ProviderName)),
            Text(data, nameof(AccountingMapping.Kind)),
            Text(data, nameof(AccountingMapping.LocalId)));
    }

    private static string Text(JsonObject data, string name)
        => data[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}

internal sealed class AccountingMappingsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => AccountingSyncConstants.RecipeSteps.Mappings;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (AccountingMappingsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The mapping id; omit it to match by provider, kind and site record, or create one.")),
                            ("ProviderName", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The accounting package's technical name, such as QuickBooksOnline or Xero.")),
                            ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Customer", "Item", "TaxCode").Description("What is mapped.")),
                            ("LocalId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The site's record: a customer as its party (Kind:Id), an item as the product id or kind:<line kind>, a tax code as the tax category code.")),
                            ("LocalName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A name to tell the site's record by.")),
                            ("ExternalId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The id of the record in the accounting package.")),
                            ("ExternalName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name of the record in the accounting package.")))
                        .Required("ProviderName", "Kind", "LocalId", "ExternalId")
                        .AdditionalProperties(true))
                    .Description("The mappings to create or update by id, or by provider, kind and site record.")),
            ],
            [AccountingMappingsRecipeStep.EntriesName]);
}

internal sealed class AccountingSyncSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name
        => nameof(AccountingSyncSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The accounting sync. No clear-text credential is here: the connection is a Data Connection, and the refresh token and the webhook key are text secrets named here.")
            .Properties(
                (nameof(AccountingSyncSettings.ProviderName), Text("The accounting package's technical name, such as QuickBooksOnline or Xero. Empty turns the sync off.")),
                (nameof(AccountingSyncSettings.ConnectionId), Text("The id of the HTTP API data connection with the package's API address and OAuth app.")),
                (nameof(AccountingSyncSettings.CompanyId), Text("The id of the company or organization in the package.")),
                (nameof(AccountingSyncSettings.RefreshTokenSecretName), Text("The name of the text secret that holds the OAuth refresh token.")),
                (nameof(AccountingSyncSettings.WebhookKey), Text("The key the package signs its webhooks with, encrypted with the site's data protection keys. A clear-text key set by a recipe can't be read, so name a secret in 'WebhookKeySecretName' or enter the key under Settings in the admin instead; a value exported from another site only works where the same data protection keys are used.")),
                (nameof(AccountingSyncSettings.WebhookKeySecretName), SecretName("accounting webhook key")),
                (nameof(AccountingSyncSettings.ExportInvoices), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether issued invoices are sent.")),
                (nameof(AccountingSyncSettings.ExportCreditNotes), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether issued credit notes are sent.")),
                (nameof(AccountingSyncSettings.ImportPayments), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether payments recorded in the package are brought back to their invoices.")),
                (nameof(AccountingSyncSettings.ExportFrom), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The first issue day of the documents sent, as yyyy-MM-dd.")),
                (nameof(AccountingSyncSettings.DefaultItemId), Text("The package's item for lines with no product and no item mapped to their kind.")),
                (nameof(AccountingSyncSettings.DeferredRevenueItemId), Text("The package's item, posting to deferred revenue, for prepaid lines.")),
                (nameof(AccountingSyncSettings.DeferredRevenueAccountId), Text("The deferred revenue account the per-period release takes the amount from.")),
                (nameof(AccountingSyncSettings.RevenueAccountId), Text("The revenue account the per-period release puts the amount in.")),
                (nameof(AccountingSyncSettings.ExportPrepaidUsage), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the prepaid usage of each ended period is released from deferred revenue.")))
            .AdditionalProperties(true);

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);
}
