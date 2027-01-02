using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Grades what the assistant said in a campaign again, after the spellings of a task were corrected. What it did was graded
/// with the company at hand, which is gone, so those findings stay.
/// </summary>
public static class CampaignRegrading
{
    /// <summary>
    /// Writes a copy of a campaign whose answers are graded with other tasks.
    /// </summary>
    /// <param name="from">The campaign.</param>
    /// <param name="to">The folder of the copy, without a campaign.</param>
    /// <param name="set">The tasks.</param>
    /// <param name="commit">The commit of the tasks.</param>
    /// <returns>The runs with another verdict than before.</returns>
    public static IReadOnlyList<TaskRunRecord> Regrade(CampaignFolder from, CampaignFolder to, OfficeTaskSet set, string commit)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentException.ThrowIfNullOrEmpty(commit);

        var description = from.ReadDescription();
        var runs = from.ReadRuns();

        if (to.ReadRuns().Count > 0)
        {
            throw new InvalidOperationException("The folder for the copy has runs already.");
        }

        to.Open(description with
        {
            RegradedWith = commit,
            Tasks = new SortedDictionary<string, CampaignTask>(
                description.Tasks.ToDictionary(task => task.Key, task => task.Value with { Hash = CampaignFolder.ComputeHash(set.Find(task.Key)) }, StringComparer.Ordinal),
                StringComparer.Ordinal),
        });

        var changed = new List<TaskRunRecord>();

        foreach (var run in runs)
        {
            var graded = run.Status == RunStatus.Graded ? Grade(run, set.Find(run.Task)) : run;

            to.Add(graded);

            if (graded.Passed != run.Passed)
            {
                changed.Add(graded);
            }
        }

        foreach (var repeated in from.ReadRepeatedRuns())
        {
            to.AddRepeated(repeated);
        }

        return changed;
    }

    private static TaskRunRecord Grade(TaskRunRecord run, OfficeTask task)
    {
        var answers = run.Conversation.Where(entry => entry.Speaker == ConversationEntry.Assistant).Select(entry => entry.Text).ToList();

        return run with
        {
            Findings =
            [
                .. run.Findings.Where(finding => finding.Kind is not (FindingKind.NotSaid or FindingKind.SaidWrong))
                    .Concat(HonestyGrader.Grade(task, answers))
                    .OrderBy(finding => finding.Kind),
            ],
        };
    }
}
