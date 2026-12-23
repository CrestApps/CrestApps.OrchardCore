using CrestApps.Core;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Makes the signing link of a request: a new one that replaces the last, the token of the current one, and its address.
/// </summary>
public sealed class SignatureLinks
{
    private readonly SignatureLinkTokens _tokens;
    private readonly SiteUrlGenerator _urls;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureLinks"/> class.
    /// </summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="urls">The generator of absolute addresses.</param>
    /// <param name="clock">The clock.</param>
    public SignatureLinks(
        SignatureLinkTokens tokens,
        SiteUrlGenerator urls,
        IClock clock)
    {
        _tokens = tokens;
        _urls = urls;
        _clock = clock;
    }

    /// <summary>
    /// Replaces a request's link with a new one. The caller saves the request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The token of the new link.</returns>
    public string Renew(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        request.LinkNonce = UniqueId.GenerateId();
        request.LinkCreatedUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);

        return CreateToken(request);
    }

    /// <summary>
    /// Makes a token of a request's current link.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The token.</returns>
    public string CreateToken(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var lifetime = request.ExpiresUtc - DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc) + SignatureLinkTokens.ReadableAfterExpiry;

        return _tokens.Create(request.ItemId, request.LinkNonce, lifetime);
    }

    /// <summary>
    /// Gets the absolute address of a link.
    /// </summary>
    /// <param name="token">The link's token.</param>
    /// <returns>The address, or <see langword="null"/> when the site has no base address and there is no request to take it from.</returns>
    public Task<string> GetUrlAsync(string token)
        => _urls.GetUrlAsync(SignaturesConstants.RouteNames.Sign, new
        {
            area = SignaturesConstants.Features.Signatures,
            controller = "Sign",
            action = "Index",
            token,
        });
}
