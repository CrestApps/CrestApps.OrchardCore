using System.Globalization;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Carries the time a survey's draft last changed through the AI tools as text (its ticks, as the admin pages carry it
/// through a form), so a tool that replaces the draft can refuse a draft someone changed after the assistant read it.
/// Text, not a number: the ticks are larger than a JSON number keeps exactly.
/// </summary>
internal static class SurveyDraftStampText
{
    /// <summary>
    /// Gets the stamp of a draft time.
    /// </summary>
    /// <param name="draftModifiedUtc">The time the draft last changed.</param>
    /// <returns>The stamp, or <see langword="null"/>.</returns>
    public static string From(DateTime? draftModifiedUtc)
        => draftModifiedUtc?.Ticks.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a stamp.
    /// </summary>
    /// <param name="stamp">The stamp.</param>
    /// <param name="draftModifiedUtc">The draft time.</param>
    /// <returns><see langword="true"/> when the stamp is valid.</returns>
    public static bool TryRead(string stamp, out DateTime draftModifiedUtc)
    {
        draftModifiedUtc = default;

        if (!long.TryParse(stamp?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) || ticks <= 0 || ticks > DateTime.MaxValue.Ticks)
        {
            return false;
        }

        draftModifiedUtc = new DateTime(ticks, DateTimeKind.Utc);

        return true;
    }
}
