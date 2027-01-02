using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class AccountingDocumentExportedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingDocumentExportedEvent);

    protected override string DisplayText => "Accounting Document Exported";

    protected override string Description => "Starts when an invoice, a credit note or a prepaid release is created in the accounting package. Input: EntryId, Provider, Kind, LocalId, LocalNumber, ExternalId, ExternalNumber, Amount and Currency.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
