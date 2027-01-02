namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// The same thing to finish, in every course that has it.
/// </summary>
/// <param name="Kind">The kind of records.</param>
/// <param name="KindTitle">The name of the kind for people.</param>
/// <param name="Code">The code of the reason.</param>
/// <param name="Text">What is the matter.</param>
/// <param name="Advice">What to do about it.</param>
/// <param name="Items">One for each course, or a single one.</param>
public sealed record MoodleTodoGroup(string Kind, string KindTitle, string Code, string Text, string Advice, IReadOnlyList<MoodleTodo> Items)
{
    /// <summary>
    /// Gets how many records it is about.
    /// </summary>
    public long Count => Items.Sum(item => item.Count);

    /// <summary>
    /// Gets a value indicating whether all of it was done.
    /// </summary>
    public bool IsDone => Items.All(item => item.Mark is not null);
}
