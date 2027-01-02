using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// How far an export is. It is written after each step, so a try that was stopped goes on from there.
/// </summary>
internal sealed class ExportState
{
    private const string FileName = "state.json";

    /// <summary>
    /// Gets or sets what decides the content of the package.
    /// </summary>
    public string Fingerprint { get; set; }

    /// <summary>
    /// Gets or sets the manifest as far as it is known.
    /// </summary>
    public SitePackageManifest Manifest { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the records are written.
    /// </summary>
    public bool HasRecords { get; set; }

    /// <summary>
    /// Reads the state of an export.
    /// </summary>
    /// <param name="folder">The work folder.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The state, or <see langword="null"/> when nothing was started.</returns>
    public static async Task<ExportState> ReadAsync(string folder, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, FileName);

        return File.Exists(path)
            ? JsonSerializer.Deserialize(await File.ReadAllBytesAsync(path, cancellationToken), ExportStateJson.Default.ExportState)
            : null;
    }

    /// <summary>
    /// Forgets the state.
    /// </summary>
    /// <param name="folder">The work folder.</param>
    public static void Delete(string folder)
        => File.Delete(Path.Combine(folder, FileName));

    /// <summary>
    /// Writes the state.
    /// </summary>
    /// <param name="folder">The work folder.</param>
    public void Write(string folder)
    {
        var path = Path.Combine(folder, FileName);

        using (var file = new FileStream(path + ".part", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, this, ExportStateJson.Default.ExportState);
            file.Flush(flushToDisk: true);
        }

        File.Move(path + ".part", path, overwrite: true);
    }
}

/// <summary>
/// Writes and reads the state without reflection.
/// </summary>
[JsonSerializable(typeof(ExportState))]
internal sealed partial class ExportStateJson : JsonSerializerContext;
