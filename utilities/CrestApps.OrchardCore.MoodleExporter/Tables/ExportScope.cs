namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <summary>
/// What the person who runs the exporter leaves out.
/// </summary>
/// <param name="FrontPageId">The id of the course Moodle uses for its front page. It isn't a course.</param>
/// <param name="Courses">The only courses to export, or <see langword="null"/> for all.</param>
/// <param name="WithoutCourses">The courses to leave out.</param>
/// <param name="ActiveSince">Leaves out people who haven't been on the site since, in seconds since 1970.</param>
/// <param name="HasPasswords">Whether the hashes of passwords are exported.</param>
internal sealed record ExportScope(
    long FrontPageId,
    IReadOnlyCollection<long> Courses,
    IReadOnlyCollection<long> WithoutCourses,
    long? ActiveSince,
    bool HasPasswords);
