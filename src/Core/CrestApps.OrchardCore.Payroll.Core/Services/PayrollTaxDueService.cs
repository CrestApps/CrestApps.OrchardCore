using System.Globalization;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Payroll.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Documents;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="IPayrollTaxDueService"/>.
/// </summary>
public sealed class PayrollTaxDueService : IPayrollTaxDueService
{
    /// <summary>
    /// How many days before the due date people are told.
    /// </summary>
    public const int NoticeDays = 5;

    private readonly ITaxLiabilityService _liabilities;
    private readonly IPayrollFilingService _filings;
    private readonly IPayrollFilingManager _filingManager;
    private readonly IEmployerManager _employers;
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly TaxDepositCalendar _calendar;
    private readonly IEnumerable<ITaxAgencyProvider> _agencies;
    private readonly ILocalClock _localClock;
    private readonly IServiceProvider _services;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxDueService"/> class.
    /// </summary>
    /// <param name="liabilities">The liabilities.</param>
    /// <param name="filings">The forms.</param>
    /// <param name="filingManager">The filings.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="statements">The statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="calendar">The deposit calendar.</param>
    /// <param name="agencies">The agencies, for their working days.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="services">The services, for users and notifications when those features are on.</param>
    /// <param name="localizerFactory">Localizes the names of the forms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollTaxDueService(
        ITaxLiabilityService liabilities,
        IPayrollFilingService filings,
        IPayrollFilingManager filingManager,
        IEmployerManager employers,
        PayStatementStore statements,
        IPayProfileManager profiles,
        TaxDepositCalendar calendar,
        IEnumerable<ITaxAgencyProvider> agencies,
        ILocalClock localClock,
        IServiceProvider services,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<PayrollTaxDueService> stringLocalizer)
    {
        _liabilities = liabilities;
        _filings = filings;
        _filingManager = filingManager;
        _employers = employers;
        _statements = statements;
        _profiles = profiles;
        _calendar = calendar;
        _agencies = agencies;
        _localClock = localClock;
        _services = services;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayrollTaxDue>> ListAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);

        var due = new List<PayrollTaxDue>();

        foreach (var period in await _liabilities.ListDueAsync(employer.ItemId, from, to, cancellationToken))
        {
            due.Add(new PayrollTaxDue(period.Key, employer.ItemId, period.DueDate, Title(period), false, period.PeriodStart.Year));
        }

        var people = await _profiles.ListByEmployersAsync([employer.ItemId], cancellationToken);
        var paidIn = new Dictionary<(DateOnly First, DateOnly Last), List<EmployeePayProfile>>();

        foreach (var form in (await _filings.FormsForAsync(employer, cancellationToken)).Where(form => form.DueMonths is not null))
        {
            for (var year = from.Year - 1; year <= to.Year; year++)
            {
                for (var quarter = form.IsQuarterly ? 1 : 0; quarter <= (form.IsQuarterly ? 4 : 0); quarter++)
                {
                    var first = new DateOnly(year, form.IsQuarterly ? ((quarter - 1) * 3) + 1 : 1, 1);
                    var last = first.AddMonths(form.IsQuarterly ? 3 : 12).AddDays(-1);
                    var day = DueDate(form, last);

                    // A form of a period with nobody it reports on is left out: whether it must be filed anyway is the
                    // agency's rule.
                    if (day < from || day > to
                        || await _filingManager.FindCurrentAsync(employer.ItemId, form.Name, year, quarter, cancellationToken) is { Status: PayrollFilingStatus.Filed }
                        || await PaidAsync(first, last) is not { Count: > 0 } paid
                        || !form.IsExpected(employer, year, paid))
                    {
                        continue;
                    }

                    var name = _localizerFactory.Localize(form.DisplayName).Value;

                    due.Add(new PayrollTaxDue(
                        $"{employer.ItemId}:{form.Name}:{year}:{quarter}",
                        employer.ItemId,
                        day,
                        quarter == 0 ? S["File {0} for {1}", name, year].Value : S["File {0} for quarter {1} of {2}", name, quarter, year].Value,
                        true,
                        year));
                }
            }
        }

        return [.. due.OrderBy(item => item.DueDate).ThenBy(item => item.IsFiling).ThenBy(item => item.Title, StringComparer.CurrentCulture)];

        async Task<List<EmployeePayProfile>> PaidAsync(DateOnly first, DateOnly last)
        {
            if (!paidIn.TryGetValue((first, last), out var paid))
            {
                var staff = await _statements.ListPaidStaffAsync(employer.ItemId, first, last, cancellationToken);

                paidIn[(first, last)] = paid = [.. people.Where(profile => staff.Contains(profile.StaffMemberId ?? string.Empty))];
            }

            return paid;
        }
    }

    /// <inheritdoc />
    public async Task<int> NotifyAsync(CancellationToken cancellationToken = default)
    {
        if (_services.GetService<INotificationService>() is not { } notifications)
        {
            return 0;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var documents = _services.GetRequiredService<IDocumentManager<PayrollTaxDueNotices>>();
        var notices = await documents.GetOrCreateMutableAsync();
        var changed = false;
        var sent = 0;

        foreach (var key in notices.Told.Where(told => told.Value < today.AddMonths(-2)).Select(told => told.Key).ToList())
        {
            changed |= notices.Told.Remove(key);
        }

        foreach (var employer in await _employers.GetAllAsync(cancellationToken))
        {
            // A few days back, so a day the site was down isn't missed.
            var due = (await ListAsync(employer, today.AddDays(-NoticeDays), today.AddDays(NoticeDays), cancellationToken))
                .Where(item => !notices.Told.TryGetValue(item.Key, out var told) || told != item.DueDate)
                .ToList();

            if (due.Count == 0)
            {
                continue;
            }

            var people = await PermissionHolders.ListUsersAsync(_services, PayrollPermissionTemplates.For(PayrollPermissions.ManagePayrollFilings, employer.ItemId, employer.Name));

            foreach (var person in people)
            {
                await notifications.SendAsync(person, Message(employer, due), cancellationToken);
                sent++;
            }

            // Nobody to tell yet: the next run tries again.
            if (people.Count > 0)
            {
                foreach (var item in due)
                {
                    notices.Told[item.Key] = item.DueDate;
                }

                changed = true;
            }
        }

        if (changed)
        {
            await documents.UpdateAsync(notices);
        }

        return sent;
    }

    private NotificationMessage Message(Employer employer, List<PayrollTaxDue> due)
    {
        var prefix = _services.GetService<IOptions<AdminOptions>>()?.Value.AdminUrlPrefix ?? "Admin";
        var page = due.TrueForAll(item => item.IsFiling) ? "filings" : "liabilities";

        return new NotificationMessage
        {
            Type = PayrollConstants.PayrollTaxDueNotificationType,
            ReferenceId = $"{employer.ItemId}:{due[0].DueDate:yyyyMMdd}",
            Subject = S["Payroll taxes of {0} are due on {1}", employer.Name, due[0].DueDate.ToString("d", CultureInfo.CurrentCulture)],
            Summary = string.Join("; ", due.Select(item => S["{0} by {1}", item.Title, item.DueDate.ToString("d", CultureInfo.CurrentCulture)].Value)),
            TextBody = string.Join(Environment.NewLine, due.Select(item => S["{0} by {1}", item.Title, item.DueDate.ToString("d", CultureInfo.CurrentCulture)].Value)),
            Url = $"~/{prefix}/payroll/{page}?employerId={Uri.EscapeDataString(employer.ItemId)}",
        };
    }

    private string Title(TaxLiabilityPeriod period)
    {
        var amount = period.Balance.ToString("N2", CultureInfo.CurrentCulture);

        return period.Group switch
        {
            TaxLiabilityGroups.Unemployment => S["Deposit {0} unemployment taxes: {1}", period.Jurisdiction, amount],
            TaxLiabilityGroups.FarmWithholding => S["Deposit {0} withholding of farm workers: {1}", period.Jurisdiction, amount],
            TaxLiabilityGroups.NonPayrollWithholding => S["Deposit {0} withholding from other payments: {1}", period.Jurisdiction, amount],
            _ when period.Agency is not null => S["Pay {0}: {1}", period.AgencyName, amount],
            _ => S["Deposit {0} withholding: {1}", period.Jurisdiction, amount],
        };
    }

    private DateOnly DueDate(IPayrollFilingForm form, DateOnly last)
    {
        var month = new DateOnly(last.Year, last.Month, 1).AddMonths(form.DueMonths.Value);
        var end = month.AddMonths(1).AddDays(-1);
        var due = form.DueDay is { } day && day < end.Day ? month.AddDays(day - 1) : end;
        var agency = _agencies
            .SelectMany(provider => provider.List())
            .FirstOrDefault(agency => agency.Code is null && string.Equals(agency.Jurisdiction, form.Jurisdiction, StringComparison.OrdinalIgnoreCase));

        while (agency?.MovesToWorkingDay == true && !_calendar.IsWorkingDay(agency, due))
        {
            due = due.AddDays(1);
        }

        return due;
    }
}
