using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The employer's answers for the Canadian slips that no pay statement holds, with Canada Payroll Filings on: the
/// dental benefits code of the T4's box 45, and the year's figures of the provinces' employer levies.
/// </summary>
internal sealed class EmployerCanadaDisplayDriver : DisplayDriver<Employer>
{
    private static readonly LocalizationSource _canadaSource = LocalizationSource.Create<EmployerCanadaDisplayDriver>("Canada");

    internal readonly IStringLocalizer S;

    public EmployerCanadaDisplayDriver(IStringLocalizer<EmployerCanadaDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Employer employer, BuildEditorContext context)
        => Edit(employer, posted: null);

    // What was typed is shown again when some of it can't be read, with the messages about it.
    private ShapeResult Edit(Employer employer, EmployerCanadaViewModel posted)
        => Initialize<EmployerCanadaViewModel>("EmployerCanada_Edit", model =>
        {
            var settings = employer.GetCanadaSettings();

            model.DentalBenefitsCode = settings.DentalBenefitsCode;
            model.Levies = posted is not null ? posted.Levies : [.. (settings.Levies ?? []).OrderByDescending(levy => levy.Year).ThenBy(levy => levy.TaxCode, StringComparer.Ordinal).Select(levy => new CanadaLevyRow
            {
                TaxCode = levy.TaxCode,
                Year = levy.Year == 0 ? null : levy.Year,
                Rate = Text(levy.Rate),
                Exemption = levy.Exemption == 0 ? null : Text(levy.Exemption),
                EstimatedPayroll = levy.EstimatedPayroll is { } estimate ? Text(estimate) : null,
                Credit = levy.Credit == 0 ? null : Text(levy.Credit),
            })];

            var rules = settings.Remittances ?? new CanadaRemittanceRules();

            model.MovesToWorkingDay = rules.MovesToWorkingDay;
            model.PublicHolidays = string.Join(Environment.NewLine, (rules.PublicHolidays ?? []).Order().Select(day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            model.QuarterlyUpTo = rules.QuarterlyUpTo is { } quarterly ? Text(quarterly) : null;
            model.MonthlyUpTo = rules.MonthlyUpTo is { } monthly ? Text(monthly) : null;
            model.TwiceMonthlyUpTo = rules.TwiceMonthlyUpTo is { } twiceMonthly ? Text(twiceMonthly) : null;

            if (posted is not null)
            {
                model.MovesToWorkingDay = posted.MovesToWorkingDay;
                model.PublicHolidays = posted.PublicHolidays;
                model.QuarterlyUpTo = posted.QuarterlyUpTo;
                model.MonthlyUpTo = posted.MonthlyUpTo;
                model.TwiceMonthlyUpTo = posted.TwiceMonthlyUpTo;
            }

            model.LevyTaxes =
            [
                new SelectListItem(S["Ontario Employer Health Tax"], CanadaLevies.Ontario),
                new SelectListItem(S["British Columbia Employer Health Tax"], CanadaLevies.BritishColumbia),
                new SelectListItem(S["Manitoba Health and Post Secondary Education Tax Levy"], CanadaLevies.Manitoba),
                new SelectListItem(S["Newfoundland and Labrador Health and Post Secondary Education Tax"], CanadaLevies.NewfoundlandAndLabrador),
                new SelectListItem(S["Quebec contribution related to labour standards"], CanadaLevies.LabourStandards),
                new SelectListItem(S["Quebec workforce skills development fund"], CanadaLevies.WorkforceSkills),
            ];
        }).Location(l => l.Zone("Content", "6").Card(_canadaSource, "60"));

    public override async Task<IDisplayResult> UpdateAsync(Employer employer, UpdateEditorContext context)
    {
        var model = new EmployerCanadaViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Which codes are allowed is EmployerHandler's rule, as for a recipe.
        var settings = employer.GetCanadaSettings();
        var errors = context.Updater.ModelState.ErrorCount;

        settings.DentalBenefitsCode = model.DentalBenefitsCode;
        settings.Levies = ReadLevies(model.Levies, context);
        settings.Remittances = ReadRemittances(model, context);
        employer.Put(settings);

        return Edit(employer, context.Updater.ModelState.ErrorCount > errors ? model : null);
    }

    private CanadaRemittanceRules ReadRemittances(EmployerCanadaViewModel model, UpdateEditorContext context)
    {
        var rules = new CanadaRemittanceRules { MovesToWorkingDay = model.MovesToWorkingDay };

        foreach (var text in (model.PublicHolidays ?? string.Empty).Split(['\r', '\n', ',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                if (!rules.PublicHolidays.Contains(day))
                {
                    rules.PublicHolidays.Add(day);
                }
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(EmployerCanadaViewModel.PublicHolidays), S["'{0}' isn't a date. Enter one date per line, such as 2026-07-01.", text]);
            }
        }

        rules.QuarterlyUpTo = Read(model.QuarterlyUpTo, nameof(EmployerCanadaViewModel.QuarterlyUpTo));
        rules.MonthlyUpTo = Read(model.MonthlyUpTo, nameof(EmployerCanadaViewModel.MonthlyUpTo));
        rules.TwiceMonthlyUpTo = Read(model.TwiceMonthlyUpTo, nameof(EmployerCanadaViewModel.TwiceMonthlyUpTo));

        return rules;

        decimal? Read(string text, string name)
        {
            if (!TryRead(text, required: false, out var amount))
            {
                context.Updater.ModelState.AddModelError(Prefix, name, S["Enter the amount as a number with a dot for decimals, such as 1200.50."]);
            }

            return amount;
        }
    }

    /// <summary>
    /// Reads the levy rows; a row with nothing typed is left out.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="context">The editor context, for errors; or <see langword="null"/>.</param>
    /// <returns>The levies.</returns>
    internal IList<CanadaLevy> ReadLevies(IEnumerable<CanadaLevyRow> rows, UpdateEditorContext context)
    {
        var levies = new List<CanadaLevy>();

        foreach (var row in rows ?? [])
        {
            if (row is null || (string.IsNullOrEmpty(row.TaxCode) && string.IsNullOrWhiteSpace(row.Rate) && row.Year is null))
            {
                continue;
            }

            if (!TryRead(row.Rate, required: true, out var rate) || !TryRead(row.Exemption, required: false, out var exemption)
                || !TryRead(row.EstimatedPayroll, required: false, out var estimate) || !TryRead(row.Credit, required: false, out var credit))
            {
                context?.Updater.ModelState.AddModelError(Prefix, nameof(EmployerCanadaViewModel.Levies), S["Enter the rate and the amounts of each employer levy as numbers with a dot for decimals, such as 1.95, or remove the row."]);

                continue;
            }

            // Which taxes, years and amounts are allowed is EmployerHandler's rule, as for a recipe.
            levies.Add(new CanadaLevy
            {
                TaxCode = row.TaxCode?.Trim(),
                Year = row.Year ?? 0,
                Rate = rate ?? 0,
                Exemption = exemption ?? 0,
                EstimatedPayroll = estimate,
                Credit = credit ?? 0,
            });
        }

        return levies;
    }

    private static bool TryRead(string text, bool required, out decimal? value)
    {
        value = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return !required;
        }

        if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        value = number;

        return true;
    }

    private static string Text(decimal value)
        => value.ToString("0.######", CultureInfo.InvariantCulture);
}
