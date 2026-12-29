using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page that creates, duplicates or renames a profile.
/// </summary>
public class ThemeProfileSettingsViewModel
{
    [Required]
    public string Name { get; set; }

    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the profile that is renamed, or that is copied, or <see langword="null"/> for a new one.
    /// </summary>
    [BindNever]
    public ThemeProfileSummary Profile { get; set; }

    [BindNever]
    public bool IsDuplicate { get; set; }
}
