namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A price of the site that is only a number, so nothing says which currency it is in.
/// </summary>
/// <param name="Title">The title of the item.</param>
/// <param name="Amount">The price.</param>
public sealed record ThemeStarterDesignPrice(string Title, decimal Amount);
