using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Subscriptions.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Subscriptions.Recipes;

/// <summary>
/// Describes <see cref="SubscriptionEntitlementPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class SubscriptionEntitlementPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(SubscriptionEntitlementPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Attaches to a subscription plan the things a subscriber is entitled to while their subscription is current.",
            (nameof(SubscriptionEntitlementPart.RoleNames), TextList("The names of the roles a subscriber holds while the subscription is current.")));
}
