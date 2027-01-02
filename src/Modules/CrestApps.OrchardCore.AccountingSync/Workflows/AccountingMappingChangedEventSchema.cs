using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class AccountingMappingChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AccountingMappingChangedEvent);

    protected override string DisplayText => "Accounting Mapping Changed";

    protected override string Description => "Starts when an accounting mapping is added, changed or removed. Input: MappingId, Provider, Kind, LocalId, ExternalId and Change (Created, Updated or Deleted).";

    protected override string Category => "Accounting";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
