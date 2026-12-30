namespace CrestApps.OrchardCore.AI.Agent.Menus;

/// <summary>
/// A menu item as visitors meet it: its text and where it leads.
/// </summary>
/// <param name="Title">The text of the menu item.</param>
/// <param name="Path">The path it leads to on this site, or <see langword="null"/> when it leads elsewhere.</param>
/// <param name="LinkedContentItemId">The ID of the content item it links to, or <see langword="null"/>.</param>
/// <param name="Parent">The ID of what holds the menu item.</param>
/// <param name="Content">The values of the menu item, without the items under it.</param>
internal sealed record MenuLink(string Title, string Path, string LinkedContentItemId, string Parent, string Content)
{
    /// <summary>
    /// Gets where the menu item leads on this site, or <see langword="null"/>.
    /// </summary>
    public string Target => LinkedContentItemId ?? Path;
}
