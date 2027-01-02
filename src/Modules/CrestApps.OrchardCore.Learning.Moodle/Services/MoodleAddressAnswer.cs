using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Where an old address of Moodle leads.
/// </summary>
/// <param name="Url">The address here, or <see langword="null"/> when a page has to explain.</param>
/// <param name="Course">The course the old page belonged to, when the visitor may see it.</param>
/// <param name="ArchiveItemId">The item of the Moodle archive with what the activity held, when the visitor may read it.</param>
public sealed record MoodleAddressAnswer(string Url, ContentItem Course = null, string ArchiveItemId = null)
{
    /// <summary>
    /// The answer that says nothing about what there is.
    /// </summary>
    public static readonly MoodleAddressAnswer Unknown = new((string)null);
}
