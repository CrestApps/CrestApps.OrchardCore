using System.Text;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// Payroll &gt; Liabilities and filings &gt; Records of employment: prepared from a person's statements when their pay
/// stops, corrected, downloaded as a payroll extract for ROE Web and kept once issued.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Canada)]
// Pay is private: the signed-in person confirms their password before seeing it.
[ConfirmPassword]
public sealed class RecordsOfEmploymentController : Controller
{
    private readonly IRecordOfEmploymentManager _manager;
    private readonly RecordsOfEmployment _records;
    private readonly IPayProfileManager _profiles;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollNames _names;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IDisplayManager<RecordOfEmployment> _displayManager;
    private readonly INotifier _notifier;
    private readonly ILocalClock _localClock;
    private readonly PayrollActivities _activities;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public RecordsOfEmploymentController(
        IRecordOfEmploymentManager manager,
        RecordsOfEmployment records,
        IPayProfileManager profiles,
        IPayrollScopeService scope,
        PayrollNames names,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<RecordOfEmployment> displayManager,
        INotifier notifier,
        ILocalClock localClock,
        PayrollActivities activities,
        IHtmlLocalizer<RecordsOfEmploymentController> htmlLocalizer,
        IStringLocalizer<RecordsOfEmploymentController> stringLocalizer)
    {
        _manager = manager;
        _records = records;
        _profiles = profiles;
        _scope = scope;
        _names = names;
        _updateModelAccessor = updateModelAccessor;
        _displayManager = displayManager;
        _notifier = notifier;
        _localClock = localClock;
        _activities = activities;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("payroll/records-of-employment", "PayrollRecordsOfEmploymentIndex")]
    public async Task<IActionResult> Index()
    {
        var scope = await _scope.GetScopeAsync(User, PayrollPermissions.ManagePayrollFilings, HttpContext.RequestAborted);

        if (scope.IsEmpty)
        {
            return Forbid();
        }

        var records = await _manager.ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds], HttpContext.RequestAborted);

        return View(new ListCatalogEntryViewModel<CatalogEntryViewModel<RecordOfEmployment>>
        {
            Models = [.. records.Select(record => new CatalogEntryViewModel<RecordOfEmployment> { Model = record })],
            List = new AdminListContext<RecordOfEmployment> { Source = records },
        });
    }

    [Admin("payroll/records-of-employment/create", "PayrollRecordsOfEmploymentCreate")]
    public async Task<IActionResult> Create(string profileId)
    {
        if ((await _scope.GetScopeAsync(User, PayrollPermissions.ManagePayrollFilings, HttpContext.RequestAborted)).IsEmpty)
        {
            return Forbid();
        }

        var record = await _manager.NewAsync();

        record.ProfileId = profileId;

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = S["New record of employment"],
            Editor = await _displayManager.BuildEditorAsync(record, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payroll/records-of-employment/create", "PayrollRecordsOfEmploymentCreate")]
    public async Task<IActionResult> CreatePost([FromServices] IEmployerManager employers)
    {
        if ((await _scope.GetScopeAsync(User, PayrollPermissions.ManagePayrollFilings, HttpContext.RequestAborted)).IsEmpty)
        {
            return Forbid();
        }

        var record = await _manager.NewAsync();
        var model = new EditCatalogEntryViewModel
        {
            DisplayName = S["New record of employment"],
            Editor = await _displayManager.UpdateEditorAsync(record, _updateModelAccessor.ModelUpdater, isNew: true),
        };

        if (!string.IsNullOrEmpty(record.ProfileId) && await _profiles.FindByIdAsync(record.ProfileId) is { } profile)
        {
            if (!await MayManageAsync(profile.EmployerId))
            {
                return Forbid();
            }

            if (!CanadaEmployers.PaysInCanada(await employers.FindByIdAsync(profile.EmployerId)))
            {
                ModelState.AddModelError(string.Empty, S["A record of employment is for people paid in Canada."]);
            }

            await _manager.SuggestAsync(record, HttpContext.RequestAborted);
            record.PreparedBy = User.Identity?.Name;
        }

        if (await CatalogEntryValidation.ValidateAsync(_manager, record, _updateModelAccessor.ModelUpdater, nameof(RecordOfEmployment)) && ModelState.IsValid)
        {
            await _manager.CreateAsync(record);
            await TellAsync(PayrollActivityKind.RecordOfEmploymentAdded, record);
            await _notifier.SuccessAsync(H["The record of employment has been prepared from the pay statements. Check it before you send it."]);

            return RedirectToAction(nameof(Edit), new { id = record.ItemId });
        }

        return View(model);
    }

    [Admin("payroll/records-of-employment/edit/{id}", "PayrollRecordsOfEmploymentEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (await FindAsync(id) is not { } record)
        {
            return NotFound();
        }

        if (!await MayManageAsync(record.EmployerId))
        {
            return Forbid();
        }

        return View(await ModelAsync(record, await _displayManager.BuildEditorAsync(record, _updateModelAccessor.ModelUpdater, isNew: false)));
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("payroll/records-of-employment/edit/{id}", "PayrollRecordsOfEmploymentEdit")]
    public async Task<IActionResult> EditPost(string id, string action, [FromServices] IEmployerManager employers, [FromServices] IPayProfileService profileService, [FromServices] IAgencyXmlSchemaService schemas)
    {
        if (await FindAsync(id) is not { } record)
        {
            return NotFound();
        }

        if (!await MayManageAsync(record.EmployerId))
        {
            return Forbid();
        }

        if (record.Status == RecordOfEmploymentStatus.Issued)
        {
            await _notifier.ErrorAsync(H["An issued record is kept as it was sent. Amend it instead."]);

            return RedirectToAction(nameof(Edit), new { id });
        }

        var editor = await _displayManager.UpdateEditorAsync(record, _updateModelAccessor.ModelUpdater, isNew: false);

        if (!await CatalogEntryValidation.ValidateAsync(_manager, record, _updateModelAccessor.ModelUpdater, nameof(RecordOfEmployment)) || !ModelState.IsValid)
        {
            return View(await ModelAsync(record, editor));
        }

        if (action == "recalculate")
        {
            await _manager.FillAsync(record, HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["The pay periods have been worked out again from the pay statements."]);
        }
        else if (action == "issue")
        {
            var problems = _records.Problems(record).ToList();

            // An issued record can't be changed, and only its serial number lets it be amended.
            if (string.IsNullOrWhiteSpace(record.SerialNumber))
            {
                problems.Add(S["Enter the serial number Service Canada gave the record: it can't be amended without it."]);
            }

            if (problems.Count > 0)
            {
                foreach (var problem in problems)
                {
                    await _notifier.ErrorAsync(H["{0}", problem]);
                }
            }
            else
            {
                record.Status = RecordOfEmploymentStatus.Issued;
                record.IssuedOn = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
                await _notifier.SuccessAsync(H["The record of employment has been marked as issued."]);
            }
        }
        else if (action != "download")
        {
            await _notifier.SuccessAsync(H["The record of employment has been updated."]);
        }

        await _manager.UpdateAsync(record);

        if (record.Status == RecordOfEmploymentStatus.Issued)
        {
            await TellAsync(PayrollActivityKind.RecordOfEmploymentIssued, record);
        }

        // The file has what was just typed.
        if (action == "download")
        {
            return await Download(id, employers, profileService, schemas);
        }

        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    [Admin("payroll/records-of-employment/amend/{id}", "PayrollRecordsOfEmploymentAmend")]
    public async Task<IActionResult> Amend(string id)
    {
        if (await FindAsync(id) is not { } issued)
        {
            return NotFound();
        }

        if (!await MayManageAsync(issued.EmployerId))
        {
            return Forbid();
        }

        if (issued.Status != RecordOfEmploymentStatus.Issued || string.IsNullOrWhiteSpace(issued.SerialNumber))
        {
            await _notifier.ErrorAsync(H["Only an issued record with its serial number can be amended."]);

            return RedirectToAction(nameof(Index));
        }

        var record = await _manager.NewAsync();

        record.ProfileId = issued.ProfileId;
        record.EmployerId = issued.EmployerId;
        record.StaffMemberId = issued.StaffMemberId;
        record.AmendsSerialNumber = issued.SerialNumber;
        record.Frequency = issued.Frequency;
        record.FirstDayWorked = issued.FirstDayWorked;
        record.LastDayPaid = issued.LastDayPaid;
        record.FinalPeriodEnd = issued.FinalPeriodEnd;
        record.Occupation = issued.Occupation;
        record.Recall = issued.Recall;
        record.RecallDate = issued.RecallDate;
        record.HoursPeriods = issued.HoursPeriods;
        record.EarningsPeriods = issued.EarningsPeriods;
        record.Periods = [.. issued.Periods.Select(period => new RecordOfEmploymentPeriod { Start = period.Start, End = period.End, Hours = period.Hours, Earnings = period.Earnings })];
        record.ReasonCode = issued.ReasonCode;
        record.VacationPay = issued.VacationPay;
        record.OtherMoney = issued.OtherMoney;
        record.Comments = issued.Comments;
        record.French = issued.French;
        record.PreparedBy = User.Identity?.Name;

        if (!await CatalogEntryValidation.ValidateAsync(_manager, record, _updateModelAccessor.ModelUpdater, nameof(RecordOfEmployment)))
        {
            // There is no form to show the reasons on: they are the same whatever the amended record says.
            foreach (var error in ModelState.Values.SelectMany(state => state.Errors))
            {
                await _notifier.ErrorAsync(H["The amended record can't be added: {0}", error.ErrorMessage]);
            }

            return RedirectToAction(nameof(Index));
        }

        await _manager.CreateAsync(record);
        await TellAsync(PayrollActivityKind.RecordOfEmploymentAdded, record);
        await _notifier.SuccessAsync(H["An amended record has been added with the issued one's figures. Correct them, then send it."]);

        return RedirectToAction(nameof(Edit), new { id = record.ItemId });
    }

    [HttpPost]
    [Admin("payroll/records-of-employment/delete/{id}", "PayrollRecordsOfEmploymentDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (await FindAsync(id) is not { } record)
        {
            return RedirectToAction(nameof(Index));
        }

        if (!await MayManageAsync(record.EmployerId))
        {
            return Forbid();
        }

        if (record.Status == RecordOfEmploymentStatus.Issued)
        {
            await _notifier.ErrorAsync(H["An issued record is kept as it was sent. Amend it instead."]);
        }
        else if (await _manager.DeleteAsync(record))
        {
            await TellAsync(PayrollActivityKind.RecordOfEmploymentRemoved, record);
            await _notifier.SuccessAsync(H["The record of employment has been removed."]);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("payroll/records-of-employment/download/{id}", "PayrollRecordsOfEmploymentDownload")]
    public async Task<IActionResult> Download(string id, [FromServices] IEmployerManager employers, [FromServices] IPayProfileService profileService, [FromServices] IAgencyXmlSchemaService schemas)
    {
        if (await FindAsync(id) is not { } record)
        {
            return NotFound();
        }

        if (!await MayDownloadAsync(record.EmployerId))
        {
            return Forbid();
        }

        var problems = new List<string>(_records.Problems(record));
        var employer = await employers.FindByIdAsync(record.EmployerId);
        var profile = await _profiles.FindByIdAsync(record.ProfileId);
        var name = CanadaFilingSums.Names(profile?.LegalName ?? await _names.StaffAsync(record.StaffMemberId));

        if (!CanadaFilingSums.IsPayrollAccount(CanadaFilingSums.PayrollAccount(employer)))
        {
            problems.Add(S["The employer's CA registration has no business number with its payroll account, such as 123456789RP0001."]);
        }

        if (string.IsNullOrWhiteSpace(employer?.ContactName) || (employer?.ContactPhone ?? string.Empty).Count(char.IsAsciiDigit) < 10)
        {
            problems.Add(S["The employer has no contact name and phone number with its area code."]);
        }

        var sin = problems.Count == 0 && profile is not null ? await profileService.RevealTaxIdAsync(profile, "Record of employment file", HttpContext.RequestAborted) : null;

        if (problems.Count == 0 && !CanadaSin.IsValid(sin))
        {
            problems.Add(S["The person's pay profile has no valid social insurance number."]);
        }

        if (problems.Count > 0)
        {
            foreach (var problem in problems)
            {
                await _notifier.ErrorAsync(H["{0}", problem]);
            }

            return RedirectToAction(nameof(Edit), new { id });
        }

        var address = profile.HomeAddress;
        var contact = CanadaFilingSums.Names(employer.ContactName);
        string[] lines = [address?.AddressLine1, address?.AddressLine2, string.Join(' ', new[] { address?.City, address?.Region }.Where(part => !string.IsNullOrWhiteSpace(part)))];
        var parties = new RoeXmlParties(
            CanadaFilingSums.PayrollAccount(employer),
            sin,
            name.First,
            name.Last,
            [.. lines.Where(line => !string.IsNullOrWhiteSpace(line))],
            address?.PostalCode,
            contact.First,
            contact.Last,
            employer.ContactPhone,
            null);
        var xml = RoeXml.Write([(record, parties)]);

        if (await schemas.CheckAsync(AgencyXmlSchemaKinds.RecordOfEmployment, xml, HttpContext.RequestAborted) is { Count: > 0 } errors)
        {
            await _notifier.ErrorAsync(H["The file doesn't follow the schema this site was given, so it wasn't made:"]);

            foreach (var error in errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }

            return RedirectToAction(nameof(Edit), new { id });
        }

        Response.Headers.CacheControl = "no-store";

        return File(Encoding.UTF8.GetBytes(xml), "application/xml", $"roe-{record.LastDayPaid:yyyy-MM-dd}-{record.ItemId}.xml");
    }

    private Task TellAsync(PayrollActivityKind kind, RecordOfEmployment record)
        => _activities.TellAsync(
            new PayrollActivity
            {
                Kind = kind,
                RecordId = record.ItemId,
                EmployerId = record.EmployerId,
                StaffMemberId = record.StaffMemberId,
                Detail = FormattableString.Invariant($"Last day paid {record.LastDayPaid:yyyy-MM-dd}"),
                Reason = record.SerialNumber,
            },
            User,
            HttpContext.RequestAborted);

    private async Task<RecordOfEmployment> FindAsync(string id)
        => string.IsNullOrEmpty(id) ? null : await _manager.FindByIdAsync(id);

    private async Task<bool> MayManageAsync(string employerId)
        => !string.IsNullOrEmpty(employerId) && await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, employerId);

    private async Task<ViewModels.RecordOfEmploymentPageViewModel> ModelAsync(RecordOfEmployment record, object editor)
        => new()
        {
            DisplayName = await _names.StaffAsync(record.StaffMemberId),
            Editor = editor,
            Record = record,
            MayDownload = await MayDownloadAsync(record.EmployerId),
        };

    // The file holds the full social insurance number.
    private async Task<bool> MayDownloadAsync(string employerId)
        => await MayManageAsync(employerId) && await _scope.AuthorizeAsync(User, PayrollPermissions.ViewTaxIds, employerId);
}
