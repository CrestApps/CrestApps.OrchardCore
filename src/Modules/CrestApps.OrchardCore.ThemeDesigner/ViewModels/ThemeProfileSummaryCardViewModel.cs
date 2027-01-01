using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The card at the top of the pages of a profile: who sees it, and what can be done with the whole of it.
/// </summary>
/// <param name="Profile">The profile.</param>
/// <param name="ReturnUrl">The local address of the page.</param>
/// <param name="DesignName">The name of the starter design whose values can be changed, if any.</param>
public sealed record ThemeProfileSummaryCardViewModel(ThemeProfileSummary Profile, string ReturnUrl, string DesignName = null);
