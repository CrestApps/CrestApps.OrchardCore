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
    /// Gets or sets the lines that could not be read.
    /// </summary>
    public IList<string> Problems { get; set; } = [];
}
