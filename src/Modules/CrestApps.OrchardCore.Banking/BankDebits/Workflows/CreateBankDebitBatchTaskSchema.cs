using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Describes the Create Bank Debit Batch task to CrestApps Recipes.
/// </summary>
internal sealed class CreateBankDebitBatchTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name => nameof(CreateBankDebitBatchTask);

    /// <inheritdoc />
    protected override string DisplayText => "Create Bank Debit Batch";

    /// <inheritdoc />
    protected override string Description => "Puts the bank debits that wait in one bank file for the next banking day, after it checked each account and authorization again. It does not send the file. Writes FileId, FileName, Count, Total, Waiting, Ended and Problems to the workflow output BankDebitBatch.";

    /// <inheritdoc />
    protected override string Category => "Banking";

    /// <inheritdoc />
    protected override IEnumerable<string> Outcomes => [CreateBankDebitBatchTask.DoneOutcome, CreateBankDebitBatchTask.NothingOutcome, CreateBankDebitBatchTask.FailedOutcome];

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("OriginatorId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id of the ACH originator that collects the money."));
    }
}
