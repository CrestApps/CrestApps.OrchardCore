using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// One change in a theme draft, as the review page and the AI list it.
/// </summary>
public sealed class ThemeDesignChange
{
    /// <summary>
    /// Gets or sets what the change is about.
    /// </summary>
    public ThemeDesignChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the template or resource name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what publishing the change does.
    /// </summary>
    public ThemeDesignChangeStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the change was last made.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets a key that identifies the change in the draft, such as <c>SiteTemplate:Layout</c>.
    /// </summary>
    public string Key => GetKey(Kind, Name);

    /// <summary>
    /// Gets the key of a template or site resource, such as <c>SiteTemplate:Layout</c>.
    /// </summary>
    /// <param name="kind">What it is.</param>
    /// <param name="name">The template or resource name.</param>
    public static string GetKey(ThemeDesignChangeKind kind, string name)
        => $"{kind}:{name}";

    /// <summary>
    /// Reads a key made by <see cref="GetKey"/>.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="name">The template or resource name.</param>
    /// <returns><see langword="true"/> when it is a key.</returns>
    public static bool TryParseKey(string key, out ThemeDesignChangeKind kind, out string name)
    {
        var separator = key?.IndexOf(':') ?? -1;

        kind = default;
        name = separator < 0 ? null : key[(separator + 1)..];

        return !string.IsNullOrEmpty(name) &&
            Enum.TryParse(key[..separator], out kind) &&
            Enum.IsDefined(kind);
    }

    /// <summary>
    /// Gets the kind of the templates of a side of the site.
    /// </summary>
    /// <param name="scope">The side of the site.</param>
    public static ThemeDesignChangeKind GetKind(ThemeDesignScope scope)
        => scope == ThemeDesignScope.Admin ? ThemeDesignChangeKind.AdminTemplate : ThemeDesignChangeKind.SiteTemplate;
}
