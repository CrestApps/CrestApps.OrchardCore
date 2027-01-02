using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Notifications.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Tells people that their statement in a filing is ready, with no amount.
/// </summary>
internal static class PayrollFilingNotices
{
    /// <summary>
    /// Tells each person once: everyone with a statement in a first filing, and of an amendment only those whose
    /// statement is new, changed or cancelled.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="filing">The filing marked as filed.</param>
    /// <param name="amended">The filing it amends, or <see langword="null"/>.</param>
    /// <param name="form">The form.</param>
    /// <param name="S">The localizer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public static async Task TellPeopleAsync(IServiceProvider services, PayrollFiling filing, PayrollFiling amended, IPayrollFilingForm form, IStringLocalizer S, CancellationToken cancellationToken)
    {
        var name = services.GetService<IStringLocalizerFactory>()?.Localize(form.DisplayName).Value ?? form.Name;
        var (ready, cancelled) = Told(filing, amended);

        foreach (var staffMemberId in ready)
        {
            await StaffNotices.SendAsync(services, staffMemberId, new NotificationMessage
            {
                Subject = S["Your {0} for {1} is ready", name, filing.Period],
                Summary = S["Open 'My pay' to see it and download it."],
                TextBody = S["Your tax form is ready in 'My pay'."],
                Url = $"~/Admin/my-pay/tax-forms/{filing.ItemId}",
                Type = PayrollConstants.TaxFormReadyNotificationType,
                ReferenceId = filing.ItemId,
            }, cancellationToken);
        }

        foreach (var staffMemberId in cancelled)
        {
            await StaffNotices.SendAsync(services, staffMemberId, new NotificationMessage
            {
                Subject = S["Your {0} for {1} was cancelled", name, filing.Period],
                Summary = S["Your employer told the agency that you have no such form. Don't use the one you had."],
                TextBody = S["Your employer cancelled a tax form it gave you. Don't use the one you had."],
                Url = "~/Admin/my-pay",
                Type = PayrollConstants.TaxFormReadyNotificationType,
                ReferenceId = filing.ItemId,
            }, cancellationToken);
        }
    }

    /// <summary>
    /// Finds who is told what.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="amended">The filing it amends, or <see langword="null"/>.</param>
    /// <returns>The staff members whose statement is ready, and those who have none any more.</returns>
    internal static (IReadOnlyList<string> Ready, IReadOnlyList<string> Cancelled) Told(PayrollFiling filing, PayrollFiling amended)
    {
        var statements = CanadaSlips.List(filing, amended);

        // A correction with a table for each person says which statements it changes.
        var hasTables = filing.Schedules.Any(schedule => schedule.StaffMemberId is not null);
        var ready = statements
            .Where(statement => statement.Type is not CanadaSlipTypes.Cancelled)
            .Where(statement => hasTables
                ? PayrollTaxStatementDocument.CorrectionFor(filing, statement.Slip) is not null || statement.Type == CanadaSlipTypes.Original
                : statement.Type != CanadaSlipTypes.Unchanged)
            .Select(statement => statement.Slip.StaffMemberId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Someone who still has another statement, such as a slip of another province, isn't told theirs is gone.
        var cancelled = statements
            .Where(statement => statement.Type == CanadaSlipTypes.Cancelled)
            .Select(statement => statement.Slip.StaffMemberId)
            .Where(id => !string.IsNullOrEmpty(id) && !filing.People.Any(person => person.StaffMemberId == id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return (ready, cancelled);
    }
}
