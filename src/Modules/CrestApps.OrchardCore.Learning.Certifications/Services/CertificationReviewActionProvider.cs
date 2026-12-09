using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Certifications.Services;

/// <summary>
/// Offers to revoke, from the review card of an enrollment, the certificates that rest on it.
/// </summary>
internal sealed class CertificationReviewActionProvider : IEnrollmentReviewActionProvider
{
    private readonly EnrollmentReviewCertifications _review;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;

    internal readonly IStringLocalizer S;

    public CertificationReviewActionProvider(
        EnrollmentReviewCertifications review,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator,
        IStringLocalizer<CertificationReviewActionProvider> stringLocalizer)
    {
        _review = review;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<EnrollmentReviewAction>> GetActionsAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        var actions = new List<EnrollmentReviewAction>();
        var httpContext = _httpContextAccessor.HttpContext;

        foreach (var (recordId, name) in await _review.ListCertificatesAsync(enrollment, cancellationToken))
        {
            actions.Add(new EnrollmentReviewAction
            {
                Text = S["Revoke the certificate {0}", name],
                Hint = S["The certificate rests on this enrollment. Revoking it shows it as revoked on its verification page at once; the review stays open until you clear it."],
                Confirmation = S["Revoke the certificate {0}?", name],
                Url = Link(httpContext, "RevokeFromReview", "CertificationPaths", new { area = "CrestApps.OrchardCore.Learning.Certifications", enrollmentId = enrollment.ItemId, recordId }),
            });
        }

        return actions;
    }

    // Without a request (the chat's AI tools), the link has no path base; the action still names the enrollment.
    private string Link(HttpContext httpContext, string action, string controller, object values)
        => httpContext is null
            ? _linkGenerator.GetPathByAction(action, controller, values)
            : _linkGenerator.GetPathByAction(httpContext, action, controller, values);
}
