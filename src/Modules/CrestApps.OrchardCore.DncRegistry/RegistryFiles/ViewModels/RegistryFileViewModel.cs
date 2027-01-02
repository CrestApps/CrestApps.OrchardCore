using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;

/// <summary>
/// One registry file in the list.
/// </summary>
public class RegistryFileViewModel
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    [BindNever]
    public RegistryFile File { get; set; }

    /// <summary>
    /// Gets or sets why the file can't be used, in words.
    /// </summary>
    [BindNever]
    public string Problem { get; set; }
}
