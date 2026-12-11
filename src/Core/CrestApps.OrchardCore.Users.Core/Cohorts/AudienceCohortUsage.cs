using CrestApps.OrchardCore.Users.Core.Audiences;
using Microsoft.Extensions.Localization;
using OrchardCore.Documents;

namespace CrestApps.OrchardCore.Users.Core.Cohorts;

/// <summary>
/// Keeps a cohort that an audience's "Cohort member" rule names from being deleted: the audience would quietly lose
/// those people, and what targets it (such as required learning) would release them. It reads the audiences' document
/// directly, since the audience service resolves the cohort rule, which needs the cohort service.
/// </summary>
public sealed class AudienceCohortUsage : ICohortUsage
{
    private readonly IDocumentManager<UserAudiencesDocument> _documents;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudienceCohortUsage"/> class.
    /// </summary>
    /// <param name="documents">The audiences' document.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AudienceCohortUsage(IDocumentManager<UserAudiencesDocument> documents, IStringLocalizer<AudienceCohortUsage> stringLocalizer)
    {
        _documents = documents;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> ListUsesAsync(string cohortId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(cohortId))
        {
            return [];
        }

        var document = await _documents.GetOrCreateImmutableAsync();

        return [.. document.Audiences
            .Where(audience => audience.Rules?.Any(rule => rule.Source == CohortUserAudienceRuleSource.SourceName && rule.Values?.Contains(cohortId, StringComparer.Ordinal) == true) == true)
            .Select(audience => S["the audience '{0}'", string.IsNullOrWhiteSpace(audience.DisplayName) ? audience.Name : audience.DisplayName].Value)];
    }
}
