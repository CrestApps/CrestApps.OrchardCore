namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// A person whose work a query asks for: a staff member and, when they have one, their user account. Sources that
/// assign work to users (tasks, tickets) match the user; sources that assign it to staff members (visits) match the
/// staff member.
/// </summary>
/// <param name="StaffMemberId">The staff member.</param>
/// <param name="UserId">Their user, or <see langword="null"/> for a person without an account.</param>
public sealed record WorkItemPerson(string StaffMemberId, string UserId);
