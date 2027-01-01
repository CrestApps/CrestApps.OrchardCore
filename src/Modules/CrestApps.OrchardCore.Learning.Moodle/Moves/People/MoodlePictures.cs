using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// The pictures of the people of a source.
/// </summary>
internal sealed class MoodlePictures
{
    // Moodle keeps a picture in three sizes. The first is the largest.
    private static readonly string[] _sizes = ["f3", "f1", "f2"];

    private readonly Dictionary<string, (int Size, string ContentHash)> _pictures;

    private MoodlePictures(Dictionary<string, (int Size, string ContentHash)> pictures)
    {
        _pictures = pictures;
    }

    /// <summary>
    /// Gets the pictures of a source. They are read once.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The pictures.</returns>
    public static Task<MoodlePictures> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodlePictures), ReadAsync);

    /// <summary>
    /// Finds the picture of a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>The hash of the file, or <see langword="null"/>.</returns>
    public string Find(MoodleRecord person)
        => person.Get("contextid") is { Length: > 0 } context && _pictures.TryGetValue(context, out var picture) ? picture.ContentHash : null;

    private static async Task<MoodlePictures> ReadAsync(IMoodleRecordSource source)
    {
        var pictures = new Dictionary<string, (int Size, string ContentHash)>(StringComparer.Ordinal);

        await foreach (var file in source.ReadAsync(MoodleTables.Files))
        {
            if (file.Get("component") != "user" || file.Get("filearea") != "icon" || file.Get("contextid") is not { Length: > 0 } context)
            {
                continue;
            }

            var size = Array.IndexOf(_sizes, Path.GetFileNameWithoutExtension(file.Get("filename")));

            if (size >= 0 && (!pictures.TryGetValue(context, out var found) || size < found.Size))
            {
                pictures[context] = (size, file.Get("contenthash"));
            }
        }

        return new MoodlePictures(pictures);
    }
}
