using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of the layout of an agency's file.
/// </summary>
public class PayrollFileLayoutViewModel
{
    public PayrollFileLayoutFormat Format { get; set; }

    public string File { get; set; }

    public string Name { get; set; }

    public int? FirstYear { get; set; }

    public int? LastYear { get; set; }

    public string Layout { get; set; }

    public string SourceTitle { get; set; }

    public string SourceUrl { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> Formats { get; set; } = [];
}
