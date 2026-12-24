namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// The editor of the task that creates a child tenant. Every field but the output name is a Liquid expression.
/// </summary>
public class CreateChildTenantTaskViewModel
{
    /// <summary>
    /// Gets or sets the display name of the child tenant.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the slug of the child tenant.
    /// </summary>
    public string Slug { get; set; }

    /// <summary>
    /// Gets or sets the description of the child tenant.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the name of the setup recipe.
    /// </summary>
    public string RecipeName { get; set; }

    /// <summary>
    /// Gets or sets the record the child tenant belongs to.
    /// </summary>
    public string Owner { get; set; }

    /// <summary>
    /// Gets or sets the name of the workflow output the task writes.
    /// </summary>
    public string OutputName { get; set; }
}
