namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// A task as a campaign knows it: what it is counted with, and what it was.
/// </summary>
/// <param name="Family">The kind of work.</param>
/// <param name="Scenario">The situation. Tasks about the same situation are not independent of each other.</param>
/// <param name="Hash">The hash of everything in it, so that two campaigns are only compared by tasks that are the same.</param>
public sealed record CampaignTask(string Family, string Scenario, string Hash);
