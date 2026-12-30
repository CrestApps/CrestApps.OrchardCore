using CrestApps.OrchardCore.Payroll.Core.Canada;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The record of employment editor.
/// </summary>
public class RecordOfEmploymentViewModel
{
    public string ProfileId { get; set; }

    public DateOnly? FirstDayWorked { get; set; }

    public DateOnly? LastDayPaid { get; set; }

    public string Occupation { get; set; }

    public string ReasonCode { get; set; }

    public string Recall { get; set; }

    public DateOnly? RecallDate { get; set; }

    public string AmendsSerialNumber { get; set; }

    public string SerialNumber { get; set; }

    public string HoursPeriods { get; set; }

    public string EarningsPeriods { get; set; }

    public IList<RecordOfEmploymentPeriodViewModel> Periods { get; set; } = [];

    public string VacationPay { get; set; }

    public string OtherMoney { get; set; }

    public string Comments { get; set; }

    public bool French { get; set; }

    [BindNever]
    public bool IsNew { get; set; }

    [BindNever]
    public RecordOfEmployment Record { get; set; }

    [BindNever]
    public string PersonName { get; set; }

    [BindNever]
    public IList<SelectListItem> Profiles { get; set; } = [];

    [BindNever]
    public IReadOnlyList<string> Problems { get; set; } = [];
}
