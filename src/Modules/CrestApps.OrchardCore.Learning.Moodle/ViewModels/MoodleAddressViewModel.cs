using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page that explains an old address of a Moodle site which leads nowhere.
/// </summary>
public class MoodleAddressViewModel
{
    /// <summary>
    /// Gets or sets what the page in Moodle was about.
    /// </summary>
    public MoodleAddressKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the address of the course the page belonged to, when the visitor may see it.
    /// </summary>
    public string CourseUrl { get; set; }

    /// <summary>
    /// Gets or sets the title of that course.
    /// </summary>
    public string CourseTitle { get; set; }

    /// <summary>
    /// Gets or sets where the Moodle archive has what the activity held, when the visitor may read it.
    /// </summary>
    public string ArchiveUrl { get; set; }

    /// <summary>
    /// Gets or sets the address to sign in and come back, for a visitor who is not signed in.
    /// </summary>
    public string SignInUrl { get; set; }

    /// <summary>
    /// Gets or sets the address of what the visitor is learning, when they are signed in.
    /// </summary>
    public string LearningUrl { get; set; }

    /// <summary>
    /// Gets or sets the address of the list of courses.
    /// </summary>
    public string CatalogUrl { get; set; }
}
