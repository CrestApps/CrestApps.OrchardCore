using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class AccountingSyncFailedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingSyncFailedEvent);

    protected override string DisplayText => "Accounting Sync Failed";

    protected override string Description => "Starts when a sync log entry is given up after its attempts or refused by the accounting package. Input: EntryId, Provider, Kind, LocalId, LocalNumber and Error.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
