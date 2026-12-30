using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The pay profile editor's main card.
/// </summary>
public class PayProfileViewModel
{
    public string StaffMemberId { get; set; }

    public string EmployerId { get; set; }

    public string PayScheduleId { get; set; }

    public string WorkerType { get; set; }

    public string OvertimeStatus { get; set; }

    public bool Tipped { get; set; }

    public bool BackupWithholding { get; set; }

    public bool WithholdFromFirstPayment { get; set; }

    public string UnemploymentJurisdiction { get; set; }

    public string[] ExemptPrograms { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> UnemploymentStates { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Programs { get; set; } = [];

    public string Status { get; set; }

    public string LegalName { get; set; }

    public string WorkSiteTeamId { get; set; }

    public DateOnly? RetroPayFrom { get; set; }

    public string DepartmentTeamId { get; set; }

    public string ActivityCode { get; set; }

    public string Job { get; set; }

    public string TaxId { get; set; }

    public bool RemoveTaxId { get; set; }

    [BindNever]
    public bool IsNew { get; set; }

    [BindNever]
    public string StaffName { get; set; }

    [BindNever]
    public string TaxIdHint { get; set; }

    [BindNever]
    public bool CanRevealTaxId { get; set; }

    [BindNever]
    public string ProfileId { get; set; }

    [BindNever]
    public IList<string> SameTaxIdStaff { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> StaffMembers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Employers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Schedules { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Teams { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CrestApps.OrchardCore.Payroll.Services.PayBlocker> Blockers { get; set; } = [];
}
