using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Names the required certifications that use a user audience, so the audience is not deleted while one does.
/// </summary>
internal sealed class RequiredCertificationAudienceUsage : IUserAudienceUsage
{
    private readonly IRequiredCertificationManager _requirements;

    public RequiredCertificationAudienceUsage(IRequiredCertificationManager requirements)
    {
        _requirements = requirements;
    }

    public async Task<IReadOnlyList<string>> ListUsesAsync(string audienceName, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(audienceName)
            ? []
            : (await _requirements.GetAllAsync(cancellationToken))
                .Where(requirement => string.Equals(requirement.AudienceName, audienceName.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(requirement => requirement.Name)
                .ToArray();
}
