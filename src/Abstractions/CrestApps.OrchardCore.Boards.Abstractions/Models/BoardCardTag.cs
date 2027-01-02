namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A badge on a card.
/// </summary>
/// <param name="Text">What the badge says.</param>
/// <param name="Icon">The classes of its Font Awesome icon, if any.</param>
/// <param name="Title">What it is, shown on hover.</param>
/// <param name="Color">The color of its icon, if any.</param>
/// <param name="Variant">A Bootstrap color the whole badge takes, such as <c>danger</c>; empty for a plain badge.</param>
public sealed record BoardCardTag(string Text, string Icon = null, string Title = null, string Color = null, string Variant = null);
