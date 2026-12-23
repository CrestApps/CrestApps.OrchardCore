using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Describes an event about a bank debit to CrestApps Recipes.
/// </summary>
internal abstract class BankDebitEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string DebitInput = " Input: DebitId, Status, PayerKind, PayerId, PayerName, Amount, Currency, Description, SourceKind, SourceId, AuthorizationId, AccountLastFour, TraceNumber, FileId, ReturnCode, Failure, NeedsReview and Actor.";

    /// <inheritdoc />
    protected override string Category => "Banking";

    /// <inheritdoc />
    protected override IEnumerable<string> Outcomes => ["Done"];

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
