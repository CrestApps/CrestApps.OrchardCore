using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.Templates.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A template or site resource at one moment: live, in a draft, or in the history. It may also say that nothing is there.
/// </summary>
internal sealed class ThemeDesignSnapshot
{
    /// <summary>
    /// The fingerprint of an item that isn't there.
    /// </summary>
    public const string NothingFingerprint = "none";

    private string _fingerprint;

    private ThemeDesignSnapshot(ThemeDesignChangeKind kind, string name)
    {
        Kind = kind;
        Name = name;
    }

    public ThemeDesignChangeKind Kind { get; }

    public string Name { get; }

    public bool Removed { get; private init; }

    public string Content { get; private init; }

    public string Description { get; private init; }

    public SiteResource Resource { get; private init; }

    /// <summary>
    /// Gets the theme or module file a template of a draft was started from. It doesn't count as a difference.
    /// </summary>
    public ThemeTemplateFile ClonedFrom { get; private init; }

    public string Key => ThemeDesignChange.GetKey(Kind, Name);

    /// <summary>
    /// Gets the source text: a template's Liquid, or a site resource's CSS or JavaScript.
    /// </summary>
    public string Text => Kind == ThemeDesignChangeKind.SiteResource ? Resource?.Content : Content;

    /// <summary>
    /// Gets a hash of everything a person can change about the item. Two snapshots with the same fingerprint are the same
    /// version. Line endings don't count, because saving an unchanged template in a browser rewrites them.
    /// </summary>
    public string Fingerprint => _fingerprint ??= ComputeFingerprint();

    public static ThemeDesignSnapshot Nothing(ThemeDesignChangeKind kind, string name)
        => new(kind, name) { Removed = true };

    public static ThemeDesignSnapshot From(ThemeDesignScope scope, string name, string content, string description)
        => new(ThemeDesignChange.GetKind(scope), name) { Content = content, Description = description };

    public static ThemeDesignSnapshot From(ThemeDesignScope scope, string name, Template template)
        => From(scope, name, template.Content, template.Description);

    public static ThemeDesignSnapshot From(SiteResource resource)
        => new(ThemeDesignChangeKind.SiteResource, resource.Name) { Resource = resource };

    public static ThemeDesignSnapshot From(TemplateDraft change)
        => change.Removed
            ? Nothing(ThemeDesignChange.GetKind(change.Scope), change.Name)
            : new(ThemeDesignChange.GetKind(change.Scope), change.Name)
            {
                Content = change.Content,
                Description = change.Description,
                ClonedFrom = change.ClonedFrom,
            };

    public static ThemeDesignSnapshot From(SiteResourceDraft change)
        => change.Removed || change.Resource is null
            ? Nothing(ThemeDesignChangeKind.SiteResource, change.Name)
            : new(ThemeDesignChangeKind.SiteResource, change.Name) { Resource = change.Resource };

    public static ThemeDesignSnapshot From(ThemeDesignVersion version)
        => version.Removed
            ? Nothing(version.Kind, version.Name)
            : new(version.Kind, version.Name) { Content = version.Content, Description = version.Description, Resource = version.Resource };

    private string ComputeFingerprint()
    {
        if (Removed)
        {
            return NothingFingerprint;
        }

        string[] parts = Resource is null
            ? [Normalize(Content), Normalize(Description)]
            :
            [
                Normalize(Resource.Content),
                Normalize(Resource.Description),
                Resource.Type.ToString(),
                Resource.Minify.ToString(),
                Resource.Target.ToString(),
                Resource.Placement.ToString(),
                Resource.Location.ToString(),
                string.Join('\n', Resource.Themes ?? []),
                string.Join('\n', Resource.Dependencies ?? []),
                Resource.Position.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Resource.Enabled.ToString(),
            ];

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(parts))));
    }

    private static string Normalize(string value)
        => (value ?? string.Empty).ReplaceLineEndings("\n").Trim();
}
