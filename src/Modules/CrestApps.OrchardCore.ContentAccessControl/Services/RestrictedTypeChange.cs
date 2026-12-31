using System.Globalization;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// How far the indexing after a change of a content type's restriction is, as <see cref="RestrictedTypesReindexStep"/> keeps it.
/// </summary>
/// <param name="Progress">Where the indexing got to.</param>
/// <param name="InHandUtc">
/// When the request that made the change last worked on it, or <see langword="null"/> when the background task does.
/// </param>
/// <param name="IsDone">Whether every item is indexed.</param>
internal readonly record struct RestrictedTypeChange(ReindexProgress Progress, DateTime? InHandUtc = null, bool IsDone = false)
{
    private const string Done = "done";
    private const char Separator = '@';

    /// <summary>
    /// Reads the kept text.
    /// </summary>
    /// <param name="text">The text.</param>
    public static RestrictedTypeChange Parse(string text)
    {
        if (text == Done)
        {
            return new RestrictedTypeChange(default, IsDone: true);
        }

        var parts = (text ?? string.Empty).Split(Separator);

        return new RestrictedTypeChange(
            ReindexProgress.Parse(parts[0]),
            parts.Length > 1 && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ? new DateTime(ticks, DateTimeKind.Utc) : null);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (IsDone)
        {
            return Done;
        }

        return InHandUtc is { } inHandUtc
            ? string.Create(CultureInfo.InvariantCulture, $"{Progress}{Separator}{inHandUtc.Ticks}")
            : Progress.ToString();
    }
}
