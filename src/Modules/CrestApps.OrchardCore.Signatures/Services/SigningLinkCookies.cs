using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Moves the token of a signing link out of the page's address. The address a person opens from their e-mail holds the
/// token, and everything on a page can read the page's address: analytics scripts, extensions, the browser's history and
/// whoever looks at the screen. So the token goes into a cookie only the server reads, and the page opens at an address
/// that names the link without opening it.
/// </summary>
internal static class SigningLinkCookies
{
    /// <summary>
    /// How long an opened link can be used without opening it from the e-mail again. Opening its page starts it again.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    private const string NamePrefix = "signing_";
    private const string PathSegment = "/sign";
    private const int KeyLength = 32;

    /// <summary>
    /// Keeps the token of a link in the browser, and returns the name of the link in the page's address. Each link has its
    /// own cookie, so several links open in one browser, an old and a new one of the same request included, don't mix.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="token">The link's token.</param>
    /// <returns>The name.</returns>
    public static string Keep(HttpContext context, string token)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(token);

        var link = GetName(token);

        context.Response.Cookies.Append(NamePrefix + link, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,

            // Not strict: the page is opened from an e-mail, and the browser would not send the cookie on the redirect.
            SameSite = SameSiteMode.Lax,
            Path = context.Request.PathBase.Add(PathSegment),
            MaxAge = Lifetime,
            IsEssential = true,
        });

        return link;
    }

    /// <summary>
    /// Reads the token of a link opened in this browser.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="link">The name of the link in the page's address.</param>
    /// <returns>The token, or <see langword="null"/> when the link was not opened here, or too long ago.</returns>
    public static string Read(HttpContext context, string link)
    {
        ArgumentNullException.ThrowIfNull(context);

        return link is { Length: KeyLength }
            && context.Request.Cookies.TryGetValue(NamePrefix + link, out var token)
            && !string.IsNullOrEmpty(token)
            && string.Equals(GetName(token), link, StringComparison.Ordinal)
                ? token
                : null;
    }

    // One way, so the address says nothing about the token.
    private static string GetName(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)))[..KeyLength];
}
