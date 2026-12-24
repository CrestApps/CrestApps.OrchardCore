namespace CrestApps.OrchardCore.Http;

/// <summary>
/// Tells local URLs from others with the same rule as ASP.NET Core's <c>IUrlHelper.IsLocalUrl</c>, for services that
/// have no request to ask.
/// </summary>
public static class LocalUrls
{
    /// <summary>
    /// Gets whether <paramref name="url"/> is local to this site: a path that starts with <c>/</c> or <c>~/</c>, but
    /// not a protocol-relative <c>//</c> or <c>/\</c> address, and with no control characters (browsers drop tabs and
    /// line breaks, so <c>/&#9;/evil.example</c> would become <c>//evil.example</c>).
    /// </summary>
    /// <param name="url">The URL to check.</param>
    /// <returns><see langword="true"/> when the URL is local.</returns>
    public static bool IsLocal(string url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        if (url[0] == '/')
        {
            if (url.Length == 1)
            {
                return true;
            }

            return url[1] != '/' && url[1] != '\\' && !HasControlCharacter(url, 1);
        }

        if (url[0] == '~' && url.Length > 1 && url[1] == '/')
        {
            if (url.Length == 2)
            {
                return true;
            }

            return url[2] != '/' && url[2] != '\\' && !HasControlCharacter(url, 2);
        }

        return false;
    }

    /// <summary>
    /// Gets whether a URL holds a control character, such as a tab or a line break, which browsers drop or refuse.
    /// </summary>
    /// <param name="url">The URL to check.</param>
    /// <returns><see langword="true"/> when it holds one.</returns>
    public static bool HasControlCharacter(string url)
        => url is not null && HasControlCharacter(url, 0);

    private static bool HasControlCharacter(string value, int startIndex)
    {
        for (var i = startIndex; i < value.Length; i++)
        {
            if (char.IsControl(value[i]))
            {
                return true;
            }
        }

        return false;
    }
}
