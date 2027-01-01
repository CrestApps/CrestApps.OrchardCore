namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// One answer a person may choose.
/// </summary>
public sealed class MoodleMappingOption
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMappingOption"/> class.
    /// </summary>
    /// <param name="value">What is saved.</param>
    /// <param name="text">What the person reads.</param>
    /// <param name="warning">What the person has to confirm when they choose it, or <see langword="null"/>.</param>
    public MoodleMappingOption(string value, string text, string warning = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);

        Value = value;
        Text = text;
        Warning = warning;
    }

    /// <summary>
    /// Gets what is saved.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Gets what the person reads.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Gets what the person has to confirm when they choose it, such as that the role opens the admin.
    /// </summary>
    public string Warning { get; }
}
