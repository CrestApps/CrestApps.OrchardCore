namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// A file of a past submission.
/// </summary>
public sealed class SubmissionFileImport
{
    /// <summary>
    /// Gets or sets the file name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets what opens the content. It is called once, and the stream is disposed afterwards.
    /// </summary>
    public Func<CancellationToken, Task<Stream>> OpenAsync { get; set; }
}
