using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Accounts.Recipes;

/// <summary>
/// Describes <see cref="AccountEmailDomainsPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class AccountEmailDomainsPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(AccountEmailDomainsPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The e-mail domains an account's people write from, such as contoso.com, so a message or request from an address on one of them is filed under the account.",
            (nameof(AccountEmailDomainsPart.Domains), TextList("The domains, lower case, without the @.")));
}
