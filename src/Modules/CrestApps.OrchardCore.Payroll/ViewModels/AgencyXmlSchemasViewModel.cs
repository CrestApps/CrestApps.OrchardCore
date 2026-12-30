using CrestApps.OrchardCore.Payroll.Core.Canada;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The page of the agencies' schema files.
/// </summary>
public class AgencyXmlSchemasViewModel
{
    public IFormFileCollection RoeFiles { get; set; }

    public IFormFileCollection T4Files { get; set; }

    [BindNever]
    public IReadOnlyList<string> RoeNames { get; set; } = [];

    [BindNever]
    public IReadOnlyList<string> T4Names { get; set; } = [];
}
