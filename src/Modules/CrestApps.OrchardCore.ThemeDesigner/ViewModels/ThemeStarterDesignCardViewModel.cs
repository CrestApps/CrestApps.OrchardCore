using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// A starter design in a dialog that adds something.
/// </summary>
/// <param name="Design">The design.</param>
/// <param name="ProfileId">The profile it is applied to, or <see langword="null"/> for a new one.</param>
/// <param name="IsApplied">Whether the profile was made from it.</param>
public sealed record ThemeStarterDesignCardViewModel(ThemeStarterDesign Design, string ProfileId = null, bool IsApplied = false);
