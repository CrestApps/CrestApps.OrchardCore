namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// The campaign whose contacts are checked ahead of time.
/// </summary>
/// <param name="Title">Its name.</param>
/// <param name="Url">The page it is managed on.</param>
public sealed record OutboundPreviewSubject(
    string Title,
    string Url);
