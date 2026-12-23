using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.TenantHierarchy.Recipes.Workflows;

/// <summary>
/// Describes the properties every child tenant workflow task shares.
/// </summary>
internal abstract class ChildTenantTaskSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string TextHint = " A plain string that supports Liquid.";

    protected override string Category => "Tenant hierarchy";

    protected override IEnumerable<string> Outcomes => ["Done", "Busy", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        foreach (var property in GetTaskProperties())
        {
            yield return property;
        }

        yield return ("OutputName", WorkflowActivitySchemaBuilders.String("The name of the workflow output that receives the child tenant and, when the task ends with Busy or Failed, the reason as Error. Defaults to 'ChildTenant'."));
    }

    protected abstract IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetTaskProperties();

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + TextHint);
}

internal sealed class CreateChildTenantTaskSchema : ChildTenantTaskSchemaBase
{
    public override string Name => "CreateChildTenantTask";

    protected override string DisplayText => "Create Child Tenant";

    protected override string Description => "Makes sure a child tenant of this parent tenant exists and is set up. The host, the database, the allowed recipes and the limit come from the parent policy";

    protected override IEnumerable<string> RequiredProperties => ["DisplayName", "Slug"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetTaskProperties()
    {
        yield return ("DisplayName", Text("The name of the child tenant."));
        yield return ("Slug", Text("The address of the child tenant: the first label of its host, in lowercase letters, digits and hyphens."));
        yield return ("Description", Text("The description of the child tenant. Optional."));
        yield return ("RecipeName", Text("The name of the setup recipe. It must be one the parent policy allows, and may be left out when the policy allows only one."));
        yield return ("Owner", Text("The record the child tenant belongs to, written as Kind:Id, such as Content: and a content item id. Optional."));
    }
}

/// <summary>
/// Describes how the tasks that suspend and resume name the child tenants.
/// </summary>
internal abstract class ChildTenantStateTaskSchemaBase : ChildTenantTaskSchemaBase
{
    protected abstract (string Name, JsonSchemaBuilder Schema) OwnProperty { get; }

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetTaskProperties()
    {
        yield return ("TenantName", Text("The tenant name or the address (slug) of the child tenant. Leave it out to name the child tenant by its owner."));
        yield return ("Owner", Text("The record the child tenant belongs to, written as Kind:Id. With TenantName as well, the child tenant must belong to it."));
        yield return ("AllOfOwner", WorkflowActivitySchemaBuilders.Boolean("Whether every child tenant of the owner is changed when more than one can be. When false, the task fails and changes none."));
        yield return OwnProperty;
    }
}

internal sealed class SuspendChildTenantTaskSchema : ChildTenantStateTaskSchemaBase
{
    public override string Name => "SuspendChildTenantTask";

    protected override string DisplayText => "Suspend Child Tenant";

    protected override string Description => "Makes sure child tenants are suspended. One that is suspended already is left as it is";

    protected override (string Name, JsonSchemaBuilder Schema) OwnProperty
        => ("Reason", Text("Why the child tenant is suspended. People see it in the list of child tenants. Optional."));
}

internal sealed class ResumeChildTenantTaskSchema : ChildTenantStateTaskSchemaBase
{
    public override string Name => "ResumeChildTenantTask";

    protected override string DisplayText => "Resume Child Tenant";

    protected override string Description => "Makes sure child tenants a workflow suspended are running. One that is running already is left as it is, and one a person suspended stays suspended";

    protected override (string Name, JsonSchemaBuilder Schema) OwnProperty
        => ("IncludeSuspendedByPerson", WorkflowActivitySchemaBuilders.Boolean("Whether child tenants a person suspended, or keeps suspended, are resumed too. Defaults to false."));
}
