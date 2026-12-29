using System.Text.Json.Serialization;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// The profile the site shows, as it was published. Every page reads it, so it holds nothing else, and publishing
/// another profile or another version is one write.
/// </summary>
public sealed class ThemePublishedProfileDocument : Document
{
    private List<ThemeProfileItem> _items = [];
    private ThemeProfileContent _content;

    /// <summary>
    /// Gets or sets the identifier of the profile, or <see langword="null"/> when none is published.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile.
    /// </summary>
    public string ProfileName { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the published version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets the items as they were published.
    /// </summary>
    public List<ThemeProfileItem> Items
    {
        get => _items;
        set
        {
            _items = value ?? [];
            _content = null;
        }
    }

    /// <summary>
    /// Gets the items, ready to look up by name.
    /// </summary>
    [JsonIgnore]
    public ThemeProfileContent Content => _content ??= new ThemeProfileContent(Items);
}
