using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// The kind of work a person bills as, such as Technician or Project Manager. A rate card prices each work role, by
/// itself or for a Time Tracker stage, and a staff member has a default one. A role in use can't be deleted: turn it
/// off instead.
/// </summary>
public sealed class WorkRole : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the short code, unique among work roles, such as <c>TECH</c>. Imports and recipes match a role by it.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the name shown to people.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the role does, for the people who choose it.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the role can be chosen for new work and cards. A role turned off still prices the cards
    /// and entries that have it.
    /// </summary>
    public bool Active { get; set; } = true;

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
