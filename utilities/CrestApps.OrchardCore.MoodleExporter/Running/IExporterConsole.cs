namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// The person who runs the exporter.
/// </summary>
internal interface IExporterConsole
{
    /// <summary>
    /// Gets a value indicating whether there is somebody to ask.
    /// </summary>
    bool CanAsk { get; }

    /// <summary>
    /// Tells something.
    /// </summary>
    /// <param name="text">The text.</param>
    void Write(string text);

    /// <summary>
    /// Asks for something.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="isSecret">Whether the answer must not show on the screen.</param>
    /// <returns>The answer, or <see langword="null"/> when there is none.</returns>
    string Ask(string question, bool isSecret = false);
}
