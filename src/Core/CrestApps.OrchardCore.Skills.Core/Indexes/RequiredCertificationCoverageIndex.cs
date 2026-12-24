using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Skills.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Skills.Core.Indexes;

/// <summary>
/// The YesSql index of the days people came under required certifications.
/// </summary>
public sealed class RequiredCertificationCoverageIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the requirement.
    /// </summary>
    public string RequirementId { get; set; }

    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }
}

/// <summary>
/// Maps coverages to <see cref="RequiredCertificationCoverageIndex"/> rows.
/// </summary>
public sealed class RequiredCertificationCoverageIndexProvider : IndexProvider<RequiredCertificationCoverage>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredCertificationCoverageIndexProvider"/> class.
    /// </summary>
    public RequiredCertificationCoverageIndexProvider()
    {
        CollectionName = SkillsConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<RequiredCertificationCoverage> context)
    {
        context.For<RequiredCertificationCoverageIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(coverage => new RequiredCertificationCoverageIndex
            {
                ItemId = coverage.ItemId,
                RequirementId = coverage.RequirementId,
                UserId = coverage.UserId,
            });
    }
}
