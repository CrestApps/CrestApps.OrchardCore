using System.Text.Json;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// A tenant as it stood at a moment: its database, media, data protection keys and every other file of its site folder, and
/// the time of its clock. The host that took it can put the tenant back with it, and another host can start with it.
/// </summary>
/// <remarks>
/// The folder is the whole snapshot, so a snapshot can be used by another process (<see cref="Load"/>).
/// </remarks>
public sealed class TenantSnapshot
{
    internal const string TenantsFileName = "tenants.json";

    private const string SiteFolderName = "site";
    private const string DescriptionFileName = "snapshot.json";

    private TenantSnapshot(string folderPath, Description description)
    {
        FolderPath = folderPath;
        TenantName = description.TenantName;
        UtcNow = description.UtcNow;
        ClockStands = description.ClockStands;
    }

    /// <summary>
    /// Gets the folder that holds the snapshot.
    /// </summary>
    public string FolderPath { get; }

    /// <summary>
    /// Gets the name of the tenant.
    /// </summary>
    public string TenantName { get; }

    /// <summary>
    /// Gets the time of the tenant's clock, in UTC, or <see langword="null"/> when its host had no clock.
    /// </summary>
    public DateTime? UtcNow { get; }

    /// <summary>
    /// Gets whether the clock stood still.
    /// </summary>
    public bool ClockStands { get; }

    internal string SitePath => Path.Combine(FolderPath, SiteFolderName);

    internal string TenantsFilePath => Path.Combine(FolderPath, TenantsFileName);

    /// <summary>
    /// Opens a snapshot that was taken before, possibly by another process.
    /// </summary>
    /// <param name="folderPath">The folder that holds it.</param>
    /// <returns>The snapshot.</returns>
    public static TenantSnapshot Load(string folderPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(folderPath);

        var path = Path.Combine(folderPath, DescriptionFileName);

        // The description is written last, so a snapshot that was cut short has none.
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"There is no complete snapshot in '{folderPath}'.");
        }

        return new TenantSnapshot(folderPath, JsonSerializer.Deserialize<Description>(File.ReadAllText(path)));
    }

    internal static async Task<TenantSnapshot> WriteDescriptionAsync(string folderPath, string tenantName, DateTime? utcNow, bool clockStands)
    {
        var description = new Description(tenantName, utcNow, clockStands);

        await File.WriteAllTextAsync(Path.Combine(folderPath, DescriptionFileName), JsonSerializer.Serialize(description));

        return new TenantSnapshot(folderPath, description);
    }

    internal static string GetSitePath(string folderPath)
        => Path.Combine(folderPath, SiteFolderName);

    private sealed record Description(string TenantName, DateTime? UtcNow, bool ClockStands);
}
