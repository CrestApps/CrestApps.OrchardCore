using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the editor of records of employment. A new record asks for the person and may leave its days empty; the
/// rest comes from the person's statements and can then be corrected. An issued record is only shown.
/// </summary>
internal sealed class RecordOfEmploymentDisplayDriver : DisplayDriver<RecordOfEmployment>
{
    private static readonly LocalizationSource _personSource = LocalizationSource.Create<RecordOfEmploymentDisplayDriver>("Person");
    private static readonly LocalizationSource _reasonSource = LocalizationSource.Create<RecordOfEmploymentDisplayDriver>("Reason and return");
    private static readonly LocalizationSource _periodsSource = LocalizationSource.Create<RecordOfEmploymentDisplayDriver>("Insurable hours and earnings");
    private static readonly LocalizationSource _paidSource = LocalizationSource.Create<RecordOfEmploymentDisplayDriver>("Paid because the person left");

    private readonly IPayProfileManager _profiles;
    private readonly EmployerStore _employers;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollNames _names;
    private readonly RecordsOfEmployment _records;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public RecordOfEmploymentDisplayDriver(
        IPayProfileManager profiles,
        EmployerStore employers,
        IPayrollScopeService scope,
        PayrollNames names,
        RecordsOfEmployment records,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<RecordOfEmploymentDisplayDriver> stringLocalizer)
    {
        _profiles = profiles;
        _employers = employers;
        _scope = scope;
        _names = names;
        _records = records;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(RecordOfEmployment record, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        var name = await _names.StaffAsync(record.StaffMemberId);
        var employer = await _names.EmployerAsync(record.EmployerId);

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{name} {employer} {record.SerialNumber} {record.ReasonCode}".ToLowerInvariant();
        }

        return Combine(
            Initialize<RecordOfEmploymentRowViewModel>("RecordOfEmployment_Fields_SummaryAdmin", model =>
            {
                model.Record = record;
                model.StaffName = name;
                model.EmployerName = employer;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("RecordOfEmployment_Tags_SummaryAdmin", record)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("RecordOfEmployment_Buttons_SummaryAdmin", record).Location("Actions:5"),
            View("RecordOfEmployment_ActionsMenu_SummaryAdmin", record).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(RecordOfEmployment record, BuildEditorContext context)
        => Editor(record, context.IsNew);

    public override async Task<IDisplayResult> UpdateAsync(RecordOfEmployment record, UpdateEditorContext context)
    {
        if (record.Status == RecordOfEmploymentStatus.Issued)
        {
            return Editor(record, isNew: false);
        }

        var model = new RecordOfEmploymentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        record.FirstDayWorked = model.FirstDayWorked ?? default;
        record.LastDayPaid = model.LastDayPaid ?? default;

        if (context.IsNew)
        {
            record.ProfileId = model.ProfileId;

            return Editor(record, isNew: true);
        }

        record.Occupation = model.Occupation?.Trim();
        record.ReasonCode = model.ReasonCode?.Trim().ToUpperInvariant();
        record.Recall = Enum.TryParse<RecordOfEmploymentRecall>(model.Recall, out var recall) ? recall : RecordOfEmploymentRecall.Unknown;
        record.RecallDate = record.Recall == RecordOfEmploymentRecall.Date ? model.RecallDate : null;
        record.AmendsSerialNumber = Trimmed(model.AmendsSerialNumber);
        record.SerialNumber = Trimmed(model.SerialNumber);
        record.HoursPeriods = Count(model.HoursPeriods, nameof(model.HoursPeriods), context);
        record.EarningsPeriods = Count(model.EarningsPeriods, nameof(model.EarningsPeriods), context);
        record.VacationPay = Number(model.VacationPay, nameof(model.VacationPay), context);
        record.OtherMoney = Number(model.OtherMoney, nameof(model.OtherMoney), context);
        record.Comments = model.Comments?.Trim();
        record.French = model.French;

        for (var i = 0; i < Math.Min(record.Periods.Count, model.Periods?.Count ?? 0); i++)
        {
            record.Periods[i].Hours = Number(model.Periods[i].Hours, $"{nameof(model.Periods)}[{i}].{nameof(RecordOfEmploymentPeriodViewModel.Hours)}", context);
            record.Periods[i].Earnings = Number(model.Periods[i].Earnings, $"{nameof(model.Periods)}[{i}].{nameof(RecordOfEmploymentPeriodViewModel.Earnings)}", context);
        }

        return Editor(record, isNew: false);
    }

    private CombinedResult Editor(RecordOfEmployment record, bool isNew)
    {
        var person = Initialize<RecordOfEmploymentViewModel>("RecordOfEmploymentPerson_Edit", async model =>
        {
            Fill(model, record);
            model.IsNew = isNew;
            model.PersonName = await _names.StaffAsync(record.StaffMemberId);

            if (isNew)
            {
                await ProfileOptionsAsync(model, record);
            }
        }).Location(l => l.Zone("Content", "1").Card(_personSource, "10"));

        if (isNew)
        {
            return Combine(person);
        }

        return Combine(
            Initialize<RecordOfEmploymentViewModel>("RecordOfEmploymentNotes_Edit", model =>
            {
                Fill(model, record);
                model.Problems = record.Status == RecordOfEmploymentStatus.Issued ? [] : _records.Problems(record);
            }).Location("Content:0"),
            person,
            Initialize<RecordOfEmploymentViewModel>("RecordOfEmploymentReason_Edit", model => Fill(model, record)).Location(l => l.Zone("Content", "2").Card(_reasonSource, "20")),
            Initialize<RecordOfEmploymentViewModel>("RecordOfEmploymentPeriods_Edit", model => Fill(model, record)).Location(l => l.Zone("Content", "3").Card(_periodsSource, "30")),
            Initialize<RecordOfEmploymentViewModel>("RecordOfEmploymentPaid_Edit", model => Fill(model, record)).Location(l => l.Zone("Content", "4").Card(_paidSource, "40")));
    }

    private static void Fill(RecordOfEmploymentViewModel model, RecordOfEmployment record)
    {
        model.Record = record;
        model.ProfileId = record.ProfileId;
        model.FirstDayWorked = record.FirstDayWorked == default ? null : record.FirstDayWorked;
        model.LastDayPaid = record.LastDayPaid == default ? null : record.LastDayPaid;
        model.Occupation = record.Occupation;
        model.ReasonCode = record.ReasonCode;
        model.Recall = record.Recall.ToString();
        model.RecallDate = record.RecallDate;
        model.AmendsSerialNumber = record.AmendsSerialNumber;
        model.SerialNumber = record.SerialNumber;
        model.HoursPeriods = record.HoursPeriods?.ToString(CultureInfo.InvariantCulture);
        model.EarningsPeriods = record.EarningsPeriods?.ToString(CultureInfo.InvariantCulture);
        model.VacationPay = Text(record.VacationPay);
        model.OtherMoney = Text(record.OtherMoney);
        model.Comments = record.Comments;
        model.French = record.French;
        model.Periods = [.. record.Periods.Select(period => new RecordOfEmploymentPeriodViewModel { Hours = Text(period.Hours), Earnings = Text(period.Earnings) })];
    }

    private async Task ProfileOptionsAsync(RecordOfEmploymentViewModel model, RecordOfEmployment record)
    {
        var scope = await _scope.GetScopeAsync(_httpContextAccessor.HttpContext?.User, PayrollPermissions.ManagePayrollFilings);
        var profiles = await _profiles.ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds]);
        var inCanada = (await _employers.GetAsync([.. profiles.Select(profile => profile.EmployerId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)]))
            .Where(CanadaEmployers.PaysInCanada)
            .Select(employer => employer.ItemId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var profile in profiles.Where(profile => inCanada.Contains(profile.EmployerId)))
        {
            model.Profiles.Add(new SelectListItem($"{await _names.StaffAsync(profile.StaffMemberId)} ({await _names.EmployerAsync(profile.EmployerId)})", profile.ItemId, profile.ItemId == record.ProfileId));
        }

        model.Profiles = [.. model.Profiles.OrderBy(option => option.Text, StringComparer.CurrentCultureIgnoreCase)];
    }

    private int? Count(string text, string field, UpdateEditorContext context)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0)
        {
            return value;
        }

        context.Updater.ModelState.AddModelError(Prefix, field, S["Type a whole number of one or more, or leave it empty to count every pay period."]);

        return null;
    }

    private decimal Number(string text, string field, UpdateEditorContext context)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        if (decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        context.Updater.ModelState.AddModelError(Prefix, field, S["Type a number of zero or more, with a dot for decimals."]);

        return 0;
    }

    private static string Text(decimal value)
        => value.ToString("0.00##", CultureInfo.InvariantCulture);

    private static string Trimmed(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
