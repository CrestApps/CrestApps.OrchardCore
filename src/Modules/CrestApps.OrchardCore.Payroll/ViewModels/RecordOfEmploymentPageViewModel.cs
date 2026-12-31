using CrestApps.OrchardCore.Payroll.Core.Canada;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The page of a record of employment.
/// </summary>
public class RecordOfEmploymentPageViewModel : CrestApps.OrchardCore.Core.Models.EditCatalogEntryViewModel
{
    public RecordOfEmployment Record { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may download the file, which holds the full social insurance
    /// number.
    /// </summary>
    public bool MayDownload { get; set; }
}
