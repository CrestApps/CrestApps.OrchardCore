using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.SiteResources.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// One thing an appearance profile changes: a template, a stylesheet, a script, or an item of a kind another module
/// adds.
/// </summary>
public sealed class ThemeProfileItem
{
    /// <summary>
    /// Gets or sets the identifier of the item in its profile. It stays the same when the item is renamed.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the item, one of <see cref="ThemeProfileItemKinds"/> or one a module adds.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the name of the item: the shape a template renders, or the name of a stylesheet or script.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the item is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the profile only leaves out what the site has by this name, so the theme's own is used.
    /// </summary>
    public bool Hidden { get; set; }

    /// <summary>
    /// Gets or sets a template's Liquid.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets a stylesheet or script with its settings, already minified and versioned.
    /// </summary>
    public SiteResource Resource { get; set; }

    /// <summary>
    /// Gets or sets what an item of another kind consists of.
    /// </summary>
    public JsonObject Properties { get; set; }

    /// <summary>
    /// Gets or sets the theme or module file a template was started from, or <see langword="null"/>.
    /// </summary>
    public ThemeTemplateFile Origin { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the item was added to the profile.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the item was last changed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the user who last changed the item.
    /// </summary>
    public string ModifiedById { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who last changed the item.
    /// </summary>
    public string ModifiedBy { get; set; }

    /// <summary>
    /// Gets or sets a value that changes with every change of the item. An editor sends back the one it opened, so a
    /// newer change of someone else isn't overwritten unseen.
    /// </summary>
    public string Revision { get; set; }

    /// <summary>
    /// Gets a hash of what the item does. Two items with the same one look the same, whoever saved them and when.
    /// </summary>
    public string GetFingerprint()
    {
        string[] parts = Hidden
            ? [Kind, Name, "hidden"]
            :
            [
                Kind,
                Name,
                Normalize(Description),
                Normalize(Content),
                Properties?.ToJsonString() ?? string.Empty,
                .. GetResourceParts(),
            ];

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(parts))));
    }

    /// <summary>
    /// Gets a copy that can be changed on its own.
    /// </summary>
    public ThemeProfileItem Clone()
        => new()
        {
            ItemId = ItemId,
            Kind = Kind,
            Name = Name,
            Description = Description,
            Hidden = Hidden,
            Content = Content,
            Resource = Resource?.Clone(),
            Properties = (JsonObject)Properties?.DeepClone(),
            Origin = Origin,
            CreatedUtc = CreatedUtc,
            ModifiedUtc = ModifiedUtc,
            ModifiedById = ModifiedById,
            ModifiedBy = ModifiedBy,
            Revision = Revision,
        };

    private string[] GetResourceParts()
        => Resource is null
            ? []
            :
            [
                Normalize(Resource.Content),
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

    private static string Normalize(string value)
        => (value ?? string.Empty).ReplaceLineEndings("\n").Trim();
}
