using System.Security.Claims;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Marks the session of a person who has a site and didn't accept the terms as they are now. A session's claims are made
/// at sign-in and again every so often, so nothing is read on each request.
/// </summary>
internal sealed class SiteTermsClaimsProvider : IUserClaimsProvider
{
    /// <summary>
    /// The claim of a session that has terms to accept.
    /// </summary>
    public const string TermsDueClaim = "site_terms_due";

    private readonly ITenantProvisioningJobStore _jobs;
    private readonly SoldSiteTerms _terms;

    public SiteTermsClaimsProvider(
        ITenantProvisioningJobStore jobs,
        SoldSiteTerms terms)
    {
        _jobs = jobs;
        _terms = terms;
    }

    /// <inheritdoc/>
    public async Task GenerateAsync(IUser user, ClaimsIdentity claims)
    {
        ArgumentNullException.ThrowIfNull(claims);

        if (user is User { UserId: { Length: > 0 } userId } &&
            (await _jobs.GetByOwnerAsync(userId)).Any(job => job.Status != TenantProvisioningStatus.Abandoned) &&
            (await _terms.GetStandingsAsync(userId)).Any(standing => !standing.IsSigned))
        {
            claims.AddClaim(new Claim(TermsDueClaim, "true"));
        }
    }
}
