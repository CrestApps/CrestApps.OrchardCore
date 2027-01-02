namespace CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;

/// <summary>
/// What a page of Moodle was about.
/// </summary>
public enum MoodleAddressKind
{
    /// <summary>
    /// A page that has no counterpart.
    /// </summary>
    Other,

    /// <summary>
    /// The front page.
    /// </summary>
    Home,

    /// <summary>
    /// A course, or a page about one.
    /// </summary>
    Course,

    /// <summary>
    /// An activity of a course.
    /// </summary>
    Activity,

    /// <summary>
    /// A file, which belonged to an activity, a course, a person or a badge.
    /// </summary>
    File,

    /// <summary>
    /// A course category.
    /// </summary>
    Category,

    /// <summary>
    /// The list of courses.
    /// </summary>
    Catalog,

    /// <summary>
    /// What a person is learning.
    /// </summary>
    Learning,

    /// <summary>
    /// The courses a person completed, and their grades.
    /// </summary>
    Results,

    /// <summary>
    /// The profile of a person.
    /// </summary>
    Person,

    /// <summary>
    /// The own account.
    /// </summary>
    Account,

    /// <summary>
    /// The page to sign in.
    /// </summary>
    SignIn,

    /// <summary>
    /// The page to get an account.
    /// </summary>
    Register,

    /// <summary>
    /// The page for a forgotten password.
    /// </summary>
    ForgottenPassword,

    /// <summary>
    /// The page that tells whether a certificate or a badge is real.
    /// </summary>
    Verification,

    /// <summary>
    /// The own certificates and badges.
    /// </summary>
    Certificates,
}
