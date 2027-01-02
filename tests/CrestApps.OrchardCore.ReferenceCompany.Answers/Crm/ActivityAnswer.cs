namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// Something that is planned with a lead or a contact and not done yet.
/// </summary>
/// <param name="Key">The key of the activity.</param>
/// <param name="Assignee">The key of the person who does it.</param>
/// <param name="ScheduledAt">When it is planned.</param>
/// <param name="IsLate">Whether that time is over.</param>
/// <param name="IsAllowed">Whether the person may be reached in the way it needs. A task needs none, and somebody can be met who doesn't want calls.</param>
public sealed record ActivityAnswer(string Key, string Assignee, DateTime ScheduledAt, bool IsLate, bool IsAllowed);
