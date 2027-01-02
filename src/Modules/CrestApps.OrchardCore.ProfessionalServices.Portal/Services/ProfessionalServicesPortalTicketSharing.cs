using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.Tickets.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// The account setting that shares an account's requests with all its members in the portal.
/// </summary>
internal sealed class ProfessionalServicesPortalTicketSharing : ITicketPortalAccountSharing
{
    private readonly IContentManager _contentManager;

    public ProfessionalServicesPortalTicketSharing(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    public async Task<bool> SharesTicketsWithMembersAsync(string accountId, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(accountId)
            && await _contentManager.GetAsync(accountId, VersionOptions.Published) is { } account
            && account.TryGet<ProfessionalServicesPortalAccountPart>(out var part)
            && part.ShareTicketsWithMembers;
}
