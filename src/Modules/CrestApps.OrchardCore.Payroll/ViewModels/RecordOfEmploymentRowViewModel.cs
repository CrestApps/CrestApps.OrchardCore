using CrestApps.OrchardCore.Payroll.Core.Canada;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// A record of employment in the list.
/// </summary>
public class RecordOfEmploymentRowViewModel
{
    public RecordOfEmployment Record { get; set; }

    public string StaffName { get; set; }

    public string EmployerName { get; set; }
}
