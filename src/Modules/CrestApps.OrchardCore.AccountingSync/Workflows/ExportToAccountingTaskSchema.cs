using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class ExportToAccountingTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(ExportToAccountingTask);

    protected override string DisplayText => "Export to Accounting";

    protected override string Description => "Queues an issued invoice or credit note for the accounting package now. A document queued before is not queued again.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Queued", "Skipped"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("DocumentKind", WorkflowActivitySchemaBuilders.String("Invoice or CreditNote. A plain string that supports Liquid."));
        yield return ("DocumentId", WorkflowActivitySchemaBuilders.String("The id of the invoice or credit note. A plain string that supports Liquid."));
    }
}
