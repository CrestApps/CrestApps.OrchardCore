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

/// <summary>
/// The hours and earnings of a pay period as they are typed.
/// </summary>
public class RecordOfEmploymentPeriodViewModel
{
    public string Hours { get; set; }

    public string Earnings { get; set; }
}

/// <summary>
/// A record of employment in the list.
/// </summary>
public class RecordOfEmploymentRowViewModel
{
    public RecordOfEmployment Record { get; set; }

    public string StaffName { get; set; }

    public string EmployerName { get; set; }
}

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

/// <summary>
/// The page of a record of employment.
/// </summary>
public class RecordOfEmploymentPageViewModel : CrestApps.OrchardCore.Core.Models.EditCatalogEntryViewModel
{
    public RecordOfEmployment Record { get; set; }
}
