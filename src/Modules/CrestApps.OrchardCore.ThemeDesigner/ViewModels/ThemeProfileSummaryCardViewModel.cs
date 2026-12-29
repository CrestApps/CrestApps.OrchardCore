using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The card at the top of the pages of a profile: who sees it, and what can be done with the whole of it.
/// </summary>
/// <param name="Profile">The profile.</param>
/// <param name="ReturnUrl">The local address of the page.</param>
/// <param name="LinksToLayers">Whether to link to the page of its layers and widgets.</param>
public sealed record ThemeProfileSummaryCardViewModel(ThemeProfileSummary Profile, string ReturnUrl, bool LinksToLayers);
