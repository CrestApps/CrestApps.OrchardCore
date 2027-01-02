using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// Writes and reads the manifest as JSON.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SitePackageManifest))]
internal sealed partial class SitePackageJson : JsonSerializerContext
{
    private static SitePackageJson _readable;

    /// <summary>
    /// Gets what writes names in the letters of their language.
    /// </summary>
    public static SitePackageJson Readable
        // Made when it is first asked for: the static fields of the generated part may be set after the ones here.
        => _readable ??= new(new JsonSerializerOptions(Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
