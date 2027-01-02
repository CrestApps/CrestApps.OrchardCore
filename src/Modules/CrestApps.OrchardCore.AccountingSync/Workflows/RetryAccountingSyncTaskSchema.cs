using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class RetryAccountingSyncTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RetryAccountingSyncTask);

    protected override string DisplayText => "Retry Accounting Sync";

    protected override string Description => "Sends again a sync log entry that failed or waits.";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Retried", "NotRetried"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("EntryId", WorkflowActivitySchemaBuilders.String("The id of the sync log entry. A plain string that supports Liquid."));
    }
}
