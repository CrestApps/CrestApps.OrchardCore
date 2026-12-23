using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Opens the link of an estimate that is a proposal on the page where it is signed.
/// </summary>
internal sealed class ProposalPageProvider : IEstimatePageProvider
{
    private readonly LinkGenerator _links;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ProposalPageProvider(LinkGenerator links, IHttpContextAccessor httpContextAccessor)
    {
        _links = links;
        _httpContextAccessor = httpContextAccessor;
    }

    public Task<string> GetPageUrlAsync(Estimate estimate, string token, CancellationToken cancellationToken = default)
        => Task.FromResult(estimate.GetProposalOffer() is not null && _httpContextAccessor.HttpContext is { } context
            ? _links.GetPathByRouteValues(context, ProposalsConstants.RouteNames.View, new { token })
            : null);
}
