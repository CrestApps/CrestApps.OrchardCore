using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// The page that invites the first administrator of a child tenant.
/// </summary>
public class ChildAdministratorViewModel
{
    /// <summary>
    /// Gets or sets the name of the person.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the person.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets the child tenant.
    /// </summary>
    [BindNever]
    public ChildTenantInfo Info { get; set; }

    /// <summary>
    /// Gets or sets the words the screens use.
    /// </summary>
    [BindNever]
    public HierarchyLabels Labels { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the parent can send e-mail.
    /// </summary>
    [BindNever]
    public bool CanSend { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link of the last invitation no longer works.
    /// </summary>
    [BindNever]
    public bool IsExpired { get; set; }

    /// <summary>
    /// Gets or sets when the last invitation was made, in the time zone of the reader.
    /// </summary>
    [BindNever]
    public DateTime InvitedLocal { get; set; }

    /// <summary>
    /// Gets or sets until when its link works, in the time zone of the reader.
    /// </summary>
    [BindNever]
    public DateTime ExpiresLocal { get; set; }

    /// <summary>
    /// Gets or sets when the person accepted, in the time zone of the reader, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public DateTime? AcceptedLocal { get; set; }
}
