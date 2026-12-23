using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Workflows;

/// <summary>
/// Describes the <see cref="PaymentAuthorizationRevokedEvent"/> to recipes.
/// </summary>
internal sealed class PaymentAuthorizationRevokedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PaymentAuthorizationRevokedEvent);

    /// <inheritdoc/>
    protected override string Category => "Payment Authorizations";

    /// <inheritdoc/>
    protected override string DisplayText => "Payment Authorization Revoked";

    /// <inheritdoc/>
    protected override string Description => "Starts when a granted payment authorization is revoked";

    /// <inheritdoc/>
    protected override IEnumerable<string> Outcomes => ["Done"];

    /// <inheritdoc/>
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context) => [];
}
