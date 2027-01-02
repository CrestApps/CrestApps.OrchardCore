namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// Reads what an invoice line of Agreement Billing bills: its agreement, and the project whose milestone it is for.
/// </summary>
public static class AgreementInvoiceLines
{
    // Agreement Billing names its lines' source: the agreement alone, or the agreement and what is billed of it.
    private const string SourceType = "Agreement";
    private const char Separator = '|';
    private const string MilestonePrefix = "milestone:";
    private const string ProjectTaskPrefix = "ProjectTask:";

    /// <summary>
    /// Gets the agreement a line bills.
    /// </summary>
    /// <param name="sourceType">What the line was billed from.</param>
    /// <param name="sourceId">The record it was billed from.</param>
    /// <returns>The agreement's id; <see langword="null"/> when no agreement billed the line.</returns>
    public static string AgreementOf(string sourceType, string sourceId)
    {
        if (!string.Equals(sourceType, SourceType, StringComparison.Ordinal) || string.IsNullOrEmpty(sourceId))
        {
            return null;
        }

        var end = sourceId.IndexOf(Separator, StringComparison.Ordinal);

        return end < 0 ? sourceId : sourceId[..end];
    }

    /// <summary>
    /// Gets the project a line of an agreement bills a milestone of.
    /// </summary>
    /// <param name="sourceId">The record the line was billed from.</param>
    /// <param name="projects">The projects by milestone, from <see cref="ProjectsByMilestone"/>.</param>
    /// <returns>The project's id, or <see langword="null"/>.</returns>
    public static string ProjectOf(string sourceId, IReadOnlyDictionary<string, string> projects)
        => sourceId is null ? null : projects.GetValueOrDefault(sourceId);

    /// <summary>
    /// Finds the project of each agreement milestone that is due on a project milestone, by the source its line has.
    /// </summary>
    /// <param name="milestones">The agreements' milestones: the agreement, the milestone and what it is due on.</param>
    /// <param name="tasks">The project milestones: their id, number and project.</param>
    /// <returns>The projects' ids by the source of the lines that bill their milestones.</returns>
    public static IReadOnlyDictionary<string, string> ProjectsByMilestone(
        IEnumerable<(string AgreementId, string MilestoneId, string DueOn)> milestones,
        IEnumerable<(string TaskId, string Number, string ProjectId)> tasks)
    {
        // An agreement names a project milestone as Projects does: by id, with or without its kind, or by number.
        var projects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (taskId, number, projectId) in tasks)
        {
            if (!string.IsNullOrEmpty(taskId))
            {
                projects[taskId] = projectId;
                projects[ProjectTaskPrefix + taskId] = projectId;
            }

            if (!string.IsNullOrEmpty(number))
            {
                projects.TryAdd(ProjectTaskPrefix + number, projectId);
            }
        }

        var byLine = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (agreementId, milestoneId, dueOn) in milestones)
        {
            if (!string.IsNullOrEmpty(dueOn) && projects.TryGetValue(dueOn, out var projectId))
            {
                byLine[agreementId + Separator + MilestonePrefix + milestoneId] = projectId;
            }
        }

        return byLine;
    }
}
