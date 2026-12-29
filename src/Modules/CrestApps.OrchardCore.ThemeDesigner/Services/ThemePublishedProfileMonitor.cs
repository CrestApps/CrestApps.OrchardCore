namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Remembers which published version this server rendered last, so each server drops its cached parts of pages when the
/// site shows another one, whichever server it was published on.
/// </summary>
internal sealed class ThemePublishedProfileMonitor
{
    private string _seen;

    /// <summary>
    /// Records the published version, and tells whether it is another one than before.
    /// </summary>
    /// <param name="versionId">The identifier of the version, or <see langword="null"/> when none is published.</param>
    public bool HasChanged(string versionId)
    {
        versionId ??= string.Empty;

        if (Volatile.Read(ref _seen) == versionId)
        {
            return false;
        }

        var before = Interlocked.Exchange(ref _seen, versionId);

        return before is not null && before != versionId;
    }
}
