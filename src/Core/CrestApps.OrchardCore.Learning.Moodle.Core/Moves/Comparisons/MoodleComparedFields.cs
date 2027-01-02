namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// What a comparison compares of a record. <see cref="MoodleComparisonText"/> has a name for each.
/// </summary>
public static class MoodleComparedFields
{
    /// <summary>
    /// The email of a person.
    /// </summary>
    public const string Email = nameof(Email);

    /// <summary>
    /// The first name of a person.
    /// </summary>
    public const string FirstName = nameof(FirstName);

    /// <summary>
    /// The last name of a person.
    /// </summary>
    public const string LastName = nameof(LastName);

    /// <summary>
    /// Whether a person may sign in.
    /// </summary>
    public const string SignIn = nameof(SignIn);

    /// <summary>
    /// The title of a course.
    /// </summary>
    public const string Title = nameof(Title);

    /// <summary>
    /// Whether the person is in the cohort.
    /// </summary>
    public const string Member = nameof(Member);

    /// <summary>
    /// Whether an enrollment gives access.
    /// </summary>
    public const string Access = nameof(Access);

    /// <summary>
    /// When the access ends.
    /// </summary>
    public const string AccessEnds = nameof(AccessEnds);

    /// <summary>
    /// How far a person is with an activity.
    /// </summary>
    public const string State = nameof(State);

    /// <summary>
    /// When something was completed.
    /// </summary>
    public const string CompletedOn = nameof(CompletedOn);

    /// <summary>
    /// The grade of a course, as a percentage.
    /// </summary>
    public const string Grade = nameof(Grade);

    /// <summary>
    /// The score of an activity, as a percentage.
    /// </summary>
    public const string Score = nameof(Score);

    /// <summary>
    /// What is in a file, by the hash Moodle keeps of it.
    /// </summary>
    public const string File = nameof(File);

    /// <summary>
    /// What a person answered.
    /// </summary>
    public const string Answers = nameof(Answers);

    /// <summary>
    /// How many anonymous answers there are.
    /// </summary>
    public const string Count = nameof(Count);

    /// <summary>
    /// How often each anonymous answer was given.
    /// </summary>
    public const string Totals = nameof(Totals);

    /// <summary>
    /// The result of each attempt.
    /// </summary>
    public const string Attempts = nameof(Attempts);

    /// <summary>
    /// When the person did something last.
    /// </summary>
    public const string LastActive = nameof(LastActive);

    /// <summary>
    /// When work was handed in.
    /// </summary>
    public const string HandedInOn = nameof(HandedInOn);

    /// <summary>
    /// The text a learner wrote.
    /// </summary>
    public const string Text = nameof(Text);

    /// <summary>
    /// What a grader wrote.
    /// </summary>
    public const string Feedback = nameof(Feedback);

    /// <summary>
    /// The old code of a certificate, which finds it here.
    /// </summary>
    public const string Code = nameof(Code);

    /// <summary>
    /// The first day of a certificate.
    /// </summary>
    public const string IssuedOn = nameof(IssuedOn);

    /// <summary>
    /// The last day of a certificate.
    /// </summary>
    public const string ExpiresOn = nameof(ExpiresOn);

    /// <summary>
    /// Whether a certificate was withdrawn.
    /// </summary>
    public const string Withdrawn = nameof(Withdrawn);

    /// <summary>
    /// Whether a person holds a skill.
    /// </summary>
    public const string Proficient = nameof(Proficient);
}
