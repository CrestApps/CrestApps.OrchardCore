namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The returns and notifications of change read from a bank's return file.
/// </summary>
public sealed class AchReturnFileReadResult
{
    /// <summary>
    /// Gets or sets the returns, in the order of the file.
    /// </summary>
    public IList<AchReturn> Returns { get; set; } = [];

    /// <summary>
    /// Gets or sets the notifications of change, in the order of the file.
    /// </summary>
    public IList<AchNotificationOfChange> Notices { get; set; } = [];

    /// <summary>
    /// Gets or sets what is wrong with the file: lines that could not be read, a missing batch or file control, and
    /// controls that count other batches or records than the file holds. Any problem means returns may be missing; the
    /// returns that were read are still given. <see cref="AchReturnFileProblem.Describe"/> gives the text of each.
    /// </summary>
    public IList<AchReturnFileProblem> Problems { get; set; } = [];
}
