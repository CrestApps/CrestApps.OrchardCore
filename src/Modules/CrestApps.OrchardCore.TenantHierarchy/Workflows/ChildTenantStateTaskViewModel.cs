namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// The editor of the tasks that suspend and resume child tenants.
/// </summary>
public class ChildTenantStateTaskViewModel
{
    /// <summary>
    /// Gets or sets the tenant name or address of the child tenant, a Liquid expression.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the record the child tenants belong to, a Liquid expression.
    /// </summary>
    public string Owner { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every child tenant of the owner is changed.
    /// </summary>
    public bool AllOfOwner { get; set; }

    /// <summary>
    /// Gets or sets why the child tenants are suspended, a Liquid expression. Only the suspend task has it.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether child tenants a person suspended are resumed too. Only the resume task has it.
    /// </summary>
    public bool IncludeSuspendedByPerson { get; set; }

    /// <summary>
    /// Gets or sets the name of the workflow output the task writes.
    /// </summary>
    public string OutputName { get; set; }
}
