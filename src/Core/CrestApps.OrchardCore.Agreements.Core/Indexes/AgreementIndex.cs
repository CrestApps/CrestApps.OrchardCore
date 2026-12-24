using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Agreements.Core.Indexes;

/// <summary>
/// Indexes agreements by number, status and account.
/// </summary>
public sealed class AgreementIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the agreement kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the agreement type it was made from.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets the version's number.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets whether it ended and its last periods are closed.
    /// </summary>
    public bool PeriodsSettled { get; set; }

    /// <summary>
    /// Gets or sets the earlier version it renewed.
    /// </summary>
    public string ParentAgreementId { get; set; }
}
