using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;

namespace CrestApps.OrchardCore.Skills.Core.Services;

/// <summary>
/// Names the site users who hold a certificate: the user it belongs to, or the users an
/// <see cref="ISkillSubjectLinkProvider"/> links to the subject it belongs to (such as the user of a staff member). A
/// certificate of a person with no user account has none.
/// </summary>
public sealed class CertificateHolderUsers
{
    private readonly IEnumerable<ISkillSubjectLinkProvider> _linkProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateHolderUsers"/> class.
    /// </summary>
    /// <param name="linkProviders">The providers of the subjects that name the same person.</param>
    public CertificateHolderUsers(IEnumerable<ISkillSubjectLinkProvider> linkProviders)
    {
        _linkProviders = linkProviders;
    }

    /// <summary>
    /// Gets the ids of the users who hold a certificate.
    /// </summary>
    /// <param name="record">The certificate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The user ids, each once; empty when no user holds it.</returns>
    public async Task<IReadOnlyList<string>> GetUserIdsAsync(CertificationRecord record, CancellationToken cancellationToken = default)
    {
        if (record is null || string.IsNullOrEmpty(record.SubjectId))
        {
            return [];
        }

        var subject = record.Subject;

        if (string.Equals(subject.Kind, SkillSubjectKind.User, StringComparison.OrdinalIgnoreCase))
        {
            return [subject.Id];
        }

        var userIds = new List<string>();

        foreach (var provider in _linkProviders)
        {
            foreach (var linked in await provider.GetLinkedSubjectsAsync(subject, cancellationToken))
            {
                if (string.Equals(linked.Kind, SkillSubjectKind.User, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(linked.Id)
                    && !userIds.Contains(linked.Id, StringComparer.Ordinal))
                {
                    userIds.Add(linked.Id);
                }
            }
        }

        return userIds;
    }

    /// <summary>
    /// Gets the subjects a signed-in user holds certificates under: their user, and the subjects linked to it.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The subjects, the user's own first.</returns>
    public async Task<IReadOnlyList<SkillSubject>> GetSubjectsAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var user = SkillSubject.User(userId);
        var subjects = new List<SkillSubject> { user };

        foreach (var provider in _linkProviders)
        {
            foreach (var linked in await provider.GetLinkedSubjectsAsync(user, cancellationToken))
            {
                if (!linked.IsEmpty && !subjects.Contains(linked))
                {
                    subjects.Add(linked);
                }
            }
        }

        return subjects;
    }
}
