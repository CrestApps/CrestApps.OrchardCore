using CrestApps.OrchardCore.Skills.Core.Indexes;
using CrestApps.OrchardCore.Skills.Core.Models;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Skills.Core.Services;

/// <summary>
/// Stores required certifications.
/// </summary>
internal sealed class RequiredCertificationStore : DocumentCatalog<RequiredCertification, RequiredCertificationIndex>
{
    public RequiredCertificationStore(ISession session)
        : base(session)
    {
        CollectionName = SkillsConstants.CollectionName;
    }

    public Task<RequiredCertification> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        var normalized = SkillsNames.Normalize(name);

        return Session.Query<RequiredCertification, RequiredCertificationIndex>(index => index.NormalizedName == normalized, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RequiredCertification>> GetEnabledAsync(CancellationToken cancellationToken = default)
    {
        var requirements = await Session.Query<RequiredCertification, RequiredCertificationIndex>(index => index.Enabled, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken);

        return requirements.ToArray();
    }

    public Task<(int Count, IReadOnlyList<RequiredCertification> Items)> SearchAsync(string search, int skip, int take, CancellationToken cancellationToken = default)
    {
        return PageByNameAsync(index => index.Name, search, skip, take, cancellationToken);
    }
}

/// <summary>
/// Stores the days people came under required certifications.
/// </summary>
internal sealed class RequiredCertificationCoverageStore : DocumentCatalog<RequiredCertificationCoverage, RequiredCertificationCoverageIndex>
{
    public RequiredCertificationCoverageStore(ISession session)
        : base(session)
    {
        CollectionName = SkillsConstants.CollectionName;
    }

    public Task<RequiredCertificationCoverage> FindAsync(string requirementId, string userId, CancellationToken cancellationToken = default)
    {
        return Session.Query<RequiredCertificationCoverage, RequiredCertificationCoverageIndex>(
            index => index.RequirementId == requirementId && index.UserId == userId,
            collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RequiredCertificationCoverage>> ListByRequirementAsync(string requirementId, CancellationToken cancellationToken = default)
    {
        var coverages = await Session.Query<RequiredCertificationCoverage, RequiredCertificationCoverageIndex>(
            index => index.RequirementId == requirementId,
            collection: CollectionName)
            .ListAsync(cancellationToken);

        return coverages.ToArray();
    }
}
