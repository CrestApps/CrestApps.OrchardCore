using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// What an amended T4 or RL-1 filing changes: a table for each slip to amend, with the boxes as filed and as they are
/// now, one for each slip to cancel, and the slips that are new. The slips that stay as they were filed aren't sent again.
/// </summary>
public sealed class CanadaCorrections : IPayrollFilingContributor
{
    private readonly IPayrollFilingManager _filings;
    private readonly ITaxFormManager _forms;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CanadaCorrections"/> class.
    /// </summary>
    /// <param name="filings">The filings.</param>
    /// <param name="forms">The tax forms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CanadaCorrections(IPayrollFilingManager filings, ITaxFormManager forms, IStringLocalizer<CanadaCorrections> stringLocalizer)
    {
        _filings = filings;
        _forms = forms;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task ContributeAsync(PayrollFilingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var filing = context.Filing;

        if (string.IsNullOrEmpty(filing.AmendsId)
            || filing.Form is not (CanadaTaxForms.FormT4 or CanadaTaxForms.FormRl1)
            || await _filings.FindAmendedAsync(filing, cancellationToken) is not { } filed
            || await _forms.FindByNameAsync(filing.Form, cancellationToken) is not { } form)
        {
            return;
        }

        Correct(form, filed, filing);
    }

    /// <summary>
    /// Adds the tables and notes of an amended filing.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <param name="filed">The filing being corrected.</param>
    /// <param name="amended">The amended filing, with the correct amounts.</param>
    public void Correct(TaxForm form, PayrollFiling filed, PayrollFiling amended)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(amended);

        var isT4 = form.Name == CanadaTaxForms.FormT4;
        var changes = CanadaSlips.List(amended, filed).Where(slip => slip.Type != CanadaSlipTypes.Unchanged).ToList();

        if (changes.Count == 0)
        {
            amended.Notes.Add(S["Nothing differs from the filed slips, so there is no slip to amend or cancel."]);

            return;
        }

        foreach (var (type, slip, before) in changes.Where(change => change.Type != CanadaSlipTypes.Original))
        {
            var cancelled = type == CanadaSlipTypes.Cancelled;
            var rows = new List<PayrollFilingScheduleRow>();

            void Row(string label, string was, string now)
                => rows.Add(new PayrollFilingScheduleRow { Label = label, Amounts = cancelled ? [was] : [was, now] });

            if (!cancelled && !string.Equals(before.Name?.Trim(), slip.Name?.Trim(), StringComparison.Ordinal))
            {
                Row(S["Name"], before.Name ?? string.Empty, slip.Name ?? string.Empty);
            }

            if (!cancelled && !PayrollFilingTaxIds.AreSame(before, slip))
            {
                Row(string.Equals(before.TaxIdHint, slip.TaxIdHint, StringComparison.Ordinal) ? S["Social insurance number, last digits (an earlier digit changed)"] : S["Social insurance number, last digits"], before.TaxIdHint ?? string.Empty, slip.TaxIdHint ?? string.Empty);
            }

            foreach (var field in form.Fields.Where(field => field.Level == TaxFormFieldLevel.Recipient))
            {
                if (field.IsText)
                {
                    var (text, isNow) = (before.Codes?.GetValueOrDefault(field.Number) ?? string.Empty, slip.Codes?.GetValueOrDefault(field.Number) ?? string.Empty);

                    if (text.Length > 0 || isNow.Length > 0)
                    {
                        Row(field.Label ?? field.Number, text, isNow);
                    }

                    continue;
                }

                var (was, now) = (before.Boxes.GetValueOrDefault(field.Number), slip.Boxes.GetValueOrDefault(field.Number));

                if (was != 0 || now != 0)
                {
                    Row(field.Label ?? field.Number, Amount(was), Amount(now));
                }
            }

            amended.Schedules.Add(new PayrollFilingSchedule
            {
                Name = form.Name + "." + type,
                Title = (isT4, cancelled) switch
                {
                    (true, true) => S["Cancelled T4 slip"],
                    (true, false) => S["Amended T4 slip"],
                    (false, true) => S["Cancelled RL-1 slip"],
                    _ => S["Amended RL-1 slip"],
                },
                Subject = string.IsNullOrEmpty(slip.Jurisdiction) ? slip.Name : S["{0} ({1})", slip.Name, slip.Jurisdiction],
                ProfileId = slip.ProfileId,
                StaffMemberId = slip.StaffMemberId,
                Jurisdiction = slip.Jurisdiction,
                Note = cancelled
                    ? S["This slip was filed and should not have been. Cancel it with the amounts it was filed with."]
                    : S["An amended slip replaces the filed one, so every box with an amount or a code is listed, changed or not."],
                RowTitle = S["Box"],
                Columns = cancelled ? [S["As filed"]] : [S["As filed"], S["Correct"]],
                Rows = rows,
            });
        }

        foreach (var added in changes.Where(change => change.Type == CanadaSlipTypes.Original))
        {
            amended.Notes.Add(S["{0} had no slip in the filed form: send an original slip for them, apart from the amended ones.", added.Slip.Name]);
        }
    }

    private static string Amount(decimal amount)
        => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
