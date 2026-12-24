namespace CrestApps.OrchardCore.AI.Agent.Media.Access;

/// <summary>
/// The folders below the listed media folder that the caller may manage. The policy hands them to the tool, which leaves
/// every other folder out, as the Media Library does.
/// </summary>
/// <param name="Paths">The paths of the folders.</param>
internal sealed record ManageableMediaFolders(IReadOnlySet<string> Paths);
