using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// A copy of a certificate holds personal data: it is served only to the person who holds the certificate (as a user, or
/// as a staff member linked to their user) and to people who may view certificates. Only people who may record
/// certificates attach or remove a copy.
/// </summary>
internal sealed class CertificateDocumentAccessProvider : IAttachmentAccessProvider
{
    private readonly ICertificationRecordService _recordService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<ISkillSubjectLinkProvider> _linkProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateDocumentAccessProvider"/> class.
    /// </summary>
    /// <param name="recordService">The certificate service.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="linkProviders">The providers of the subjects that name the same person.</param>
    public CertificateDocumentAccessProvider(
        ICertificationRecordService recordService,
        IAuthorizationService authorizationService,
        IEnumerable<ISkillSubjectLinkProvider> linkProviders)
    {
        _recordService = recordService;
        _authorizationService = authorizationService;
        _linkProviders = linkProviders;
    }

    /// <inheritdoc/>
    public string OwnerKind => SkillsConstants.CertificateDocumentOwnerKind;

    /// <inheritdoc/>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var record = await _recordService.FindByIdAsync(owner.Id, cancellationToken);

        if (record is null)
        {
            return false;
        }

        return await _authorizationService.AuthorizeAsync(user, SkillsPermissions.ViewSkills)
            || await IsHolderAsync(user, record, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        return await _recordService.FindByIdAsync(owner.Id, cancellationToken) is not null
            && await _authorizationService.AuthorizeAsync(user, SkillsPermissions.AssignSkills);
    }

    private async Task<bool> IsHolderAsync(ClaimsPrincipal user, CertificationRecord record, CancellationToken cancellationToken)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(record.SubjectId))
        {
            return false;
        }

        var subject = SkillSubject.User(userId);

        if (Same(subject, record.Subject))
        {
            return true;
        }

        foreach (var provider in _linkProviders)
        {
            foreach (var linked in await provider.GetLinkedSubjectsAsync(subject, cancellationToken))
            {
                if (Same(linked, record.Subject))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Same(SkillSubject first, SkillSubject second)
    {
        return string.Equals(first.Kind, second.Kind, StringComparison.OrdinalIgnoreCase)
            && string.Equals(first.Id, second.Id, StringComparison.Ordinal);
    }
}
