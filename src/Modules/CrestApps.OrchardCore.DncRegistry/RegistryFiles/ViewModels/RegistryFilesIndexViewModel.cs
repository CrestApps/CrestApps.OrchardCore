using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;

/// <summary>
/// The list of registry files, under the state of each copy.
/// </summary>
public class RegistryFilesIndexViewModel
{
    /// <summary>
    /// Gets or sets the site's copies.
    /// </summary>
    [BindNever]
    public IReadOnlyList<RegistryCopy> Copies { get; set; } = [];

    /// <summary>
    /// Gets or sets today's date at the site, which the copies' age is counted to.
    /// </summary>
    [BindNever]
    public DateOnly Today { get; set; }

    /// <summary>
    /// Gets or sets the files.
    /// </summary>
    [BindNever]
    public AdminListContext<RegistryFile> List { get; set; }
}
