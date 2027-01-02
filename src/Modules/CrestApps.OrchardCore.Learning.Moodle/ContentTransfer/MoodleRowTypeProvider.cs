using CrestApps.OrchardCore.ContentTransfer;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// The rows of a Moodle backup imported as a course: the course and the items it holds.
/// </summary>
internal sealed class MoodleRowTypeProvider : IContentImportRowTypeProvider
{
    private readonly CourseItemKindOptions _kinds;

    public MoodleRowTypeProvider(IOptions<CourseItemKindOptions> kinds)
    {
        _kinds = kinds.Value;
    }

    /// <inheritdoc />
    public IEnumerable<string> GetRowContentTypes(ContentTypeDefinition contentType)
        => contentType?.Name == LearningConstants.ContentTypes.Course
            ? MoodleCourseRows.ItemTypes
                .Where(type => _kinds.Find(MoodleCourseRows.ItemKinds[type.Key]) is not null)
                .Select(type => type.Value)
                .Prepend(LearningConstants.ContentTypes.Course)
                .Distinct(StringComparer.Ordinal)
            : [];
}
