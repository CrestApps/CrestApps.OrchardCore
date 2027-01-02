using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class AccountingPaymentImportedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingPaymentImportedEvent);

    protected override string DisplayText => "Accounting Payment Imported";

    protected override string Description => "Starts when a payment recorded in the accounting package is recorded on its invoice. Input: EntryId, Provider, InvoiceId, PaymentId, Reference, Amount and Currency.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
