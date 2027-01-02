using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// A backup that was written.
/// </summary>
/// <param name="Manifest">What it holds.</param>
/// <param name="StoredSize">How many bytes the store took for it.</param>
public sealed record SiteBackupResult(SiteBackupManifest Manifest, long StoredSize);
