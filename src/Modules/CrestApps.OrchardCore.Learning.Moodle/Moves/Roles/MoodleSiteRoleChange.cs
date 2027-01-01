namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// A role to give to a user.
/// </summary>
/// <param name="Role">The role.</param>
/// <param name="Before">The role an earlier run gave instead, or <see langword="null"/>.</param>
internal sealed record MoodleSiteRoleChange(string Role, string Before);
