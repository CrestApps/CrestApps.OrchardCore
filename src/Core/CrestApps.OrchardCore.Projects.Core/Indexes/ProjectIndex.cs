using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Maps a project to the columns its list, filters and lookups need.
/// </summary>
public sealed class ProjectIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the manager.</summary>
    public string ManagerUserId { get; set; }

    /// <summary>Gets or sets the type.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets the agreement.</summary>
    public string AgreementId { get; set; }

    /// <summary>Gets or sets the estimate the project was made from.</summary>
    public string EstimateId { get; set; }

    /// <summary>Gets or sets the start day, at midnight UTC.</summary>
    public DateTime StartDate { get; set; }

    /// <summary>Gets or sets the target end day, at midnight UTC.</summary>
    public DateTime? TargetEndDate { get; set; }

    /// <summary>Gets or sets when the project was created, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }
}
