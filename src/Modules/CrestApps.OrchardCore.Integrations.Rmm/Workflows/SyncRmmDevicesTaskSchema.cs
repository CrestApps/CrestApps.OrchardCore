using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class SyncRmmDevicesTaskSchema : RmmTaskSchema
{
    public override string Name => nameof(SyncRmmDevicesTask);

    protected override string DisplayText => "Sync RMM Devices";

    protected override string Description => "Syncs a connection's devices now.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Connection", Text("The connection, by id or name.")),
        ];
}
