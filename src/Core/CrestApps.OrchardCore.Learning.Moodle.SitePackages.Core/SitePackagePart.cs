namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// A file that goes into a package.
/// </summary>
/// <param name="Name">The name in the package.</param>
/// <param name="Path">Where the file is.</param>
/// <param name="Size">Its size in bytes.</param>
public sealed record SitePackagePart(string Name, string Path, long Size);
