using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Models;

/// <summary>
/// The record a child tenant belongs to, as one user may see it.
/// </summary>
public sealed class ChildTenantOwner
{
    /// <summary>
    /// Gets or sets the reference to the record.
    /// </summary>
    public RecordRef Record { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may see the record and it still exists. When it is
    /// <see langword="false"/>, nothing else about the record is filled in.
    /// </summary>
    public bool IsVisible { get; set; }

    /// <summary>
    /// Gets or sets the name of the kind of record, such as "Order".
    /// </summary>
    public string KindName { get; set; }

    /// <summary>
    /// Gets or sets the record's title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the address of the record's admin page, or <see langword="null"/> when it has none.
    /// </summary>
    public string Url { get; set; }
}
