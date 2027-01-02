using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// One kind of limit.
/// </summary>
public class ChildLimitRowViewModel
{
    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the limit, or <see langword="null"/> for none.
    /// </summary>
    public long? Limit { get; set; }

    /// <summary>
    /// Gets or sets the name people see.
    /// </summary>
    [BindNever]
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what is counted, and what happens at the limit.
    /// </summary>
    [BindNever]
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets what is used, as people read it.
    /// </summary>
    [BindNever]
    public string Used { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the row adds a kind the site doesn't count or have yet.
    /// </summary>
    [BindNever]
    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets the key of the row in the form.
    /// </summary>
    [BindNever]
    public string Key { get; set; }
}
