namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The returns and notifications of change read from a bank's return file.
/// </summary>
public sealed class AchReturnFileReadResult
{
    /// <summary>
    /// The most problems of one file that are kept: a broken file can have one on every line.
    /// </summary>
    public const int MaxProblems = 100;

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
    /// returns that were read are still given. <see cref="AchReturnFileProblem.Describe"/> gives the text of each. Only
    /// the first <see cref="MaxProblems"/> are kept.
    /// </summary>
    public IList<AchReturnFileProblem> Problems { get; set; } = [];

    /// <summary>
    /// Gets or sets how many problems the file has beyond those in <see cref="Problems"/>.
    /// </summary>
    public int MoreProblems { get; set; }

    /// <summary>
    /// Adds a problem, or only counts it when the first <see cref="MaxProblems"/> are already kept.
    /// </summary>
    /// <param name="problem">The problem.</param>
    public void AddProblem(AchReturnFileProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);

        if (Problems.Count < MaxProblems)
        {
            Problems.Add(problem);
        }
        else
        {
            MoreProblems++;
        }
    }
}
