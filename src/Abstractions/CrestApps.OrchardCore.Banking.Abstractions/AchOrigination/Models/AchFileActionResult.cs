namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// What recording something about a bank file did.
/// </summary>
/// <param name="Succeeded">Whether the file changed.</param>
/// <param name="File">The file as it stands, or <see langword="null"/> when there is none.</param>
/// <param name="Message">Why the file did not change, or what is left to do.</param>
public sealed record AchFileActionResult(bool Succeeded, AchOriginatedFile File, string Message = null);
