using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Indexes account mappings.</summary>
public sealed class RmmAccountMappingIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }
}
