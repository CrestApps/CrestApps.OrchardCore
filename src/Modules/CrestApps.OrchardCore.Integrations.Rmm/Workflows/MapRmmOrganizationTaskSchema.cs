using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class MapRmmOrganizationTaskSchema : RmmTaskSchema
{
    public override string Name => nameof(MapRmmOrganizationTask);

    protected override string DisplayText => "Map RMM Organization";

    protected override string Description => "Maps an organization of an RMM tool to an account, or changes its mapping.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Connection", Text("The connection, by id or name.")),
            ("Organization", Text("The organization's id in the tool.")),
            ("Account", Text("The account's id.")),
            ("Desk", Text("The desk's id; empty for the connection's desk.")),
        ];
}
