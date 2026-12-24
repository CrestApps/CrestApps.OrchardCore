using CrestApps.OrchardCore.Core.Services;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Makes and reads the tokens of signing links, on the shared <see cref="SignedTokenService"/>. A token holds the
/// request's id and the value only the request's current link holds, so a newer link replaces it.
/// </summary>
public sealed class SignatureLinkTokens
{
    /// <summary>
    /// How long a token stays readable after its request expires, so an old link still says what happened to the request
    /// instead of only that it is not valid.
    /// </summary>
    public static readonly TimeSpan ReadableAfterExpiry = TimeSpan.FromDays(365);

    private const char Separator = '.';

    private readonly SignedTokenService _tokens;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureLinkTokens"/> class.
    /// </summary>
    /// <param name="tokens">The shared signed token service.</param>
    public SignatureLinkTokens(SignedTokenService tokens)
    {
        _tokens = tokens;
    }

    /// <summary>
    /// Makes the token of a link.
    /// </summary>
    /// <param name="requestId">The request's id.</param>
    /// <param name="nonce">The value only this link holds.</param>
    /// <param name="lifetime">How long the token stays readable.</param>
    /// <returns>The token.</returns>
    public string Create(string requestId, string nonce, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrEmpty(requestId);
        ArgumentException.ThrowIfNullOrEmpty(nonce);

        return _tokens.Protect(SignaturesConstants.TokenPurpose, requestId + Separator + nonce, lifetime);
    }

    /// <summary>
    /// Reads a token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="requestId">The request's id.</param>
    /// <param name="nonce">The value the link holds.</param>
    /// <returns><see langword="true"/> when the token is one this site made and is still readable.</returns>
    public bool TryRead(string token, out string requestId, out string nonce)
    {
        requestId = null;
        nonce = null;

        var value = string.IsNullOrWhiteSpace(token) ? null : _tokens.Unprotect(SignaturesConstants.TokenPurpose, token.Trim());
        var separator = value?.IndexOf(Separator, StringComparison.Ordinal) ?? -1;

        if (separator <= 0 || separator == value.Length - 1)
        {
            return false;
        }

        requestId = value[..separator];
        nonce = value[(separator + 1)..];

        return true;
    }
}
