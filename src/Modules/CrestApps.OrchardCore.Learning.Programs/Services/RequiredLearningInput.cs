using CrestApps.OrchardCore.Learning.Programs.Models;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// The values of a required learning rule as its page shows and posts them.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Enabled">Whether the rule is applied.</param>
/// <param name="TargetKind">The kind of what is required.</param>
/// <param name="TargetId">The id of what is required.</param>
/// <param name="AudienceName">The audience it is required of.</param>
/// <param name="UserNames">The user names of other people it is required of, separated by commas.</param>
/// <param name="DueRule">How the due date is set.</param>
/// <param name="DueDate">The due day, for a fixed date.</param>
/// <param name="DueDays">The number of days, for the rules that count days.</param>
/// <param name="ReminderDays">How many days before the due date reminders are sent, separated by commas.</param>
/// <param name="EscalateAfterDays">How many days after the due date the manager is told, or <see langword="null"/>.</param>
public sealed record RequiredLearningInput(
    string Name,
    bool Enabled,
    string TargetKind,
    string TargetId,
    string AudienceName,
    string UserNames,
    RequiredLearningDueRule DueRule,
    DateOnly? DueDate,
    int DueDays,
    string ReminderDays,
    int? EscalateAfterDays);
