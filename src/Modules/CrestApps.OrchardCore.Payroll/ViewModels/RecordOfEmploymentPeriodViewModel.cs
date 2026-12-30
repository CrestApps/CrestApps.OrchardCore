using CrestApps.OrchardCore.Payroll.Core.Canada;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The hours and earnings of a pay period as they are typed.
/// </summary>
public class RecordOfEmploymentPeriodViewModel
{
    public string Hours { get; set; }

    public string Earnings { get; set; }
}
