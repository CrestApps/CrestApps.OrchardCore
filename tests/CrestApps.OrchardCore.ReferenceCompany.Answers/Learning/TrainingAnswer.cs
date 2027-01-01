namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How a person stands with something they have to learn or hold.
/// </summary>
/// <param name="Person">The key of the person in the staff table.</param>
/// <param name="Requirement">The key of the requirement.</param>
/// <param name="State">Completed, Exempt, Overdue, InProgress or Required.</param>
/// <param name="DueOn">The last day it is in time.</param>
public sealed record TrainingAnswer(string Person, string Requirement, string State, DateOnly DueOn);
