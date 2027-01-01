namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// An activity or resource of a Moodle course (a course module).
/// </summary>
public sealed class MoodleActivity
{
    /// <summary>Gets or sets the course module id.</summary>
    public string ModuleId { get; set; }

    /// <summary>Gets or sets the id of the activity in the table of its module.</summary>
    public string InstanceId { get; set; }

    /// <summary>Gets or sets the module, such as <c>scorm</c>, <c>quiz</c>, <c>resource</c>, <c>url</c>, <c>page</c> or <c>label</c>.</summary>
    public string ModuleName { get; set; }

    /// <summary>Gets or sets the id of its section.</summary>
    public string SectionId { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether students see it.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Gets or sets the completion tracking: 0 none, 1 manual, 2 automatic.</summary>
    public int Completion { get; set; }

    /// <summary>Gets or sets whether viewing it completes it.</summary>
    public bool CompletionView { get; set; }

    /// <summary>Gets or sets whether receiving a grade completes it.</summary>
    public bool CompletionUseGrade { get; set; }

    /// <summary>Gets or sets whether a passing grade completes it.</summary>
    public bool CompletionPassGrade { get; set; }

    /// <summary>Gets or sets the context id of the activity, which its files belong to.</summary>
    public string ContextId { get; set; }

    /// <summary>Gets or sets the settings of the module, by element name (<c>intro</c>, <c>externalurl</c>, <c>timelimit</c>...).</summary>
    public IDictionary<string, string> Settings { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets or sets the files the activity refers to.</summary>
    public IList<MoodleFile> Files { get; set; } = [];

    /// <summary>Gets or sets the most points of its grade item.</summary>
    public decimal? GradeMax { get; set; }

    /// <summary>Gets or sets the grade to pass of its grade item.</summary>
    public decimal? GradePass { get; set; }

    /// <summary>Gets or sets the slots of a quiz, in order.</summary>
    public IList<MoodleQuizSlot> Slots { get; set; } = [];

    /// <summary>Gets or sets the restrictions of the activity, as Moodle's availability JSON, or <see langword="null"/>.</summary>
    public string Availability { get; set; }

    /// <summary>
    /// Gets or sets the repeated records of the module's settings, by element name, such as the <c>item</c> records of a
    /// feedback, the <c>option</c> records of a choice or the <c>plugin_config</c> records of an assignment.
    /// </summary>
    public IDictionary<string, IList<IDictionary<string, string>>> Records { get; set; } = new Dictionary<string, IList<IDictionary<string, string>>>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the records of an element name, in order.
    /// </summary>
    /// <param name="element">The element name, such as <c>item</c>.</param>
    /// <returns>The records, each its values by element name.</returns>
    public IList<IDictionary<string, string>> RecordsOf(string element)
        => Records.TryGetValue(element, out var records) ? records : [];

    /// <summary>
    /// Gets a setting, or <see langword="null"/> when the activity does not have it.
    /// </summary>
    /// <param name="name">The element name.</param>
    /// <returns>The value.</returns>
    public string Get(string name)
        => Settings.TryGetValue(name, out var value) ? value : null;
}
