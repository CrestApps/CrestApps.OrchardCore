using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;

/// <summary>
/// The form that uploads a registry file.
/// </summary>
public class RegistryFileUploadViewModel
{
    /// <summary>
    /// Gets or sets the country whose registry the file is from.
    /// </summary>
    public string Country { get; set; }

    /// <summary>
    /// Gets or sets what the file holds.
    /// </summary>
    public RegistryFileKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the day it was downloaded.
    /// </summary>
    public DateOnly? DownloadedOn { get; set; }

    /// <summary>
    /// Gets or sets the area codes the site subscribed to, separated by commas or spaces.
    /// </summary>
    public string AreaCodes { get; set; }

    /// <summary>
    /// Gets or sets the number of records the registry says the file holds.
    /// </summary>
    public long? ExpectedRecords { get; set; }

    /// <summary>
    /// Gets or sets the uploaded file.
    /// </summary>
    public IFormFile File { get; set; }

    /// <summary>
    /// Gets or sets the countries to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Countries { get; set; } = [];

    /// <summary>
    /// Gets or sets the rendered form.
    /// </summary>
    [BindNever]
    public dynamic Editor { get; set; }
}
