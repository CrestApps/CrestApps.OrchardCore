using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Skills.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Skills.Core.Indexes;

/// <summary>
/// The YesSql index of required certifications.
/// </summary>
public sealed class RequiredCertificationIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the requirement name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the name in upper case, for finding a name whatever its case.
    /// </summary>
    public string NormalizedName { get; set; }

    /// <summary>
    /// Gets or sets the certification it requires.
    /// </summary>
    public string CertificationId { get; set; }

    /// <summary>
    /// Gets or sets whether the requirement applies.
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// Maps required certifications to <see cref="RequiredCertificationIndex"/> rows.
/// </summary>
public sealed class RequiredCertificationIndexProvider : IndexProvider<RequiredCertification>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredCertificationIndexProvider"/> class.
    /// </summary>
    public RequiredCertificationIndexProvider()
    {
        CollectionName = SkillsConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<RequiredCertification> context)
    {
        context.For<RequiredCertificationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(requirement => new RequiredCertificationIndex
            {
                ItemId = requirement.ItemId,
                Name = requirement.Name,
                NormalizedName = SkillsNames.Normalize(requirement.Name),
                CertificationId = requirement.CertificationId,
                Enabled = requirement.Enabled,
            });
    }
}
