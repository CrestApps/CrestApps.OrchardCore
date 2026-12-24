using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Workflows;

/// <summary>
/// Describes the <see cref="PaymentAuthorizationGrantedEvent"/> to recipes.
/// </summary>
internal sealed class PaymentAuthorizationGrantedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PaymentAuthorizationGrantedEvent);

    /// <inheritdoc/>
    protected override string Category => "Payment Authorizations";

    /// <inheritdoc/>
    protected override string DisplayText => "Payment Authorization Granted";

    /// <inheritdoc/>
    protected override string Description => "Starts when a payer signs a payment authorization";

    /// <inheritdoc/>
    protected override IEnumerable<string> Outcomes => ["Done"];

    /// <inheritdoc/>
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context) => [];
}
