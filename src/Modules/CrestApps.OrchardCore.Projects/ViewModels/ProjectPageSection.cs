namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// A tab another feature adds to the project page.
/// </summary>
/// <param name="Name">The tab's id.</param>
/// <param name="Title">The tab's title.</param>
/// <param name="Shape">The shape it shows.</param>
public sealed record ProjectPageSection(string Name, string Title, object Shape);
