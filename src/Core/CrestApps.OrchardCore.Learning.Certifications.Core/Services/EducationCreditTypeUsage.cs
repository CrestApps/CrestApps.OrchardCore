using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Certifications.Core.Services;

/// <summary>
/// Finds what still uses an education credit type: a certification path that requires credits of it, or a course or
/// learning path that awards it. A type in use is not deleted, since those would then require or award nothing. Credits
/// already earned do not count: they stay when the type goes.
/// </summary>
public sealed class EducationCreditTypeUsage
{
    private const int MaxUses = 10;

    private readonly ICertificationPathService _paths;
    private readonly ICertificationManager _certifications;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EducationCreditTypeUsage"/> class.
    /// </summary>
    public EducationCreditTypeUsage(
        ICertificationPathService paths,
        ICertificationManager certifications,
        IContentDefinitionManager contentDefinitionManager,
        ISession session,
        IStringLocalizer<EducationCreditTypeUsage> stringLocalizer)
    {
        _paths = paths;
        _certifications = certifications;
        _contentDefinitionManager = contentDefinitionManager;
        _session = session;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists what uses a credit type, up to ten.
    /// </summary>
    /// <param name="typeId">The credit type's id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The uses, in words; empty when nothing uses it.</returns>
    public async Task<IReadOnlyList<string>> ListUsesAsync(string typeId, CancellationToken cancellationToken = default)
    {
        var uses = new List<string>();

        if (string.IsNullOrEmpty(typeId))
        {
            return uses;
        }

        foreach (var path in await _paths.ListAsync(cancellationToken))
        {
            if (path.InitialRequirements.Concat(path.RenewalRequirements).Any(requirement => requirement.Kind == CertificationsConstants.RequirementKinds.CreditsEarned && requirement.TargetId == typeId))
            {
                var certification = await _certifications.FindByIdAsync(path.CertificationId, cancellationToken);

                uses.Add(S["the certification '{0}', which requires it", certification?.Name ?? path.CertificationId]);
            }
        }

        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == nameof(EducationCreditsPart)))
            .Select(type => type.Name)
            .ToArray();

        if (types.Length > 0)
        {
            var items = await _session.Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ContentType.IsIn(types)).ListAsync(cancellationToken);

            foreach (var item in items)
            {
                if (item.TryGet<EducationCreditsPart>(out var part) && part.Awards.Any(award => award.CreditTypeId == typeId))
                {
                    uses.Add(S["'{0}', which awards it", item.DisplayText ?? item.ContentItemId]);
                }
            }
        }

        return uses.Take(MaxUses).ToArray();
    }

    /// <summary>
    /// Says why a credit type cannot be deleted, or <see langword="null"/> when nothing uses it.
    /// </summary>
    /// <param name="typeId">The credit type's id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public async Task<string> DescribeInUseAsync(string typeId, CancellationToken cancellationToken = default)
    {
        var uses = await ListUsesAsync(typeId, cancellationToken);

        return uses.Count == 0
            ? null
            : S["The credit type is in use by {0}. Remove it from them first; credits already earned stay either way.", string.Join(", ", uses)].Value;
    }
}
