namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// One file of one side.
/// </summary>
/// <param name="Path">The path from the repository root, with forward slashes.</param>
/// <param name="Text">The content.</param>
internal sealed record SourceFile(string Path, string Text);
