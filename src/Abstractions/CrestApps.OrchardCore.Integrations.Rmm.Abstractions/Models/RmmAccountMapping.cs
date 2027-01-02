using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Models;

/// <summary>
/// Maps an organization (client) of an RMM tool to an account, and optionally to a desk.
/// </summary>
public sealed class RmmAccountMapping : CatalogItem, IAuditedModel
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the organization's name in the tool.</summary>
    public string ExternalOrganizationName { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the desk of the organization's alerts, or <see langword="null"/> for the connection's.</summary>
    public string DeskId { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
