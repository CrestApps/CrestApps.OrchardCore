using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Tells whether the page being rendered is the copy the previewer reads, which marks what each template draws. Only a
/// request with the previewer's header, by someone who may change how the site looks, is one.
/// </summary>
internal sealed class ThemeShapeTrace
{
    /// <summary>
    /// The request header that carries the id the marks of the page start with.
    /// </summary>
    public const string Header = "X-Theme-Designer-Trace";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ThemeDesignAccess _access;

    private bool _resolved;
    private string _id;

    public ThemeShapeTrace(
        IHttpContextAccessor httpContextAccessor,
        ThemeDesignAccess access)
    {
        _httpContextAccessor = httpContextAccessor;
        _access = access;
    }

    /// <summary>
    /// Gets the id the marks of the page start with, or <see langword="null"/> when the page isn't marked. The previewer
    /// makes up a new one for each page, so nothing on the page can pass for a mark.
    /// </summary>
    public async ValueTask<string> GetIdAsync()
    {
        if (_resolved)
        {
            return _id;
        }

        // Asked for every shape of every page: without the header nothing else is looked up.
        if (_httpContextAccessor.HttpContext is { } httpContext &&
            httpContext.Request.Headers.TryGetValue(Header, out var value) &&
            Guid.TryParseExact(value, "N", out var id) &&
            await _access.CanDesignAsync())
        {
            _id = id.ToString("N");

            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.Headers[HeaderNames.CacheControl] = "no-store";
            }
        }

        _resolved = true;

        return _id;
    }
}
