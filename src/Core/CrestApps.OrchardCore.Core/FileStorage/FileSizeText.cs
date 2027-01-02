namespace CrestApps.OrchardCore.Core.FileStorage;

/// <summary>
/// Writes sizes the way people read them.
/// </summary>
public static class FileSizeText
{
    private const int UnitSize = 1024;

    private static readonly string[] _units = ["bytes", "KB", "MB", "GB", "TB"];

    /// <summary>
    /// Writes a size in its largest whole unit, in the culture of the reader, such as <c>1.5 MB</c>.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>The text.</returns>
    public static string Format(long bytes)
    {
        double size = bytes;
        var unit = 0;

        while (size >= UnitSize && unit < _units.Length - 1)
        {
            size /= UnitSize;
            unit++;
        }

        return $"{size:0.##} {_units[unit]}";
    }
}
