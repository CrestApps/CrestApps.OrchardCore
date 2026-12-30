using System.Globalization;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Payroll.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Documents;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Security.Services;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="IPayrollTaxDueNotifier"/>, which sends through Orchard Notifications when that feature is on.
/// </summary>
public sealed class PayrollTaxDueNotifier : IPayrollTaxDueNotifier
{
    /// <summary>
    /// How many days before the due date people are told.
    /// </summary>
    public const int NoticeDays = 5;

    private readonly IPayrollTaxDueService _due;
    private readonly IEmployerManager _employers;
    private readonly ILocalClock _localClock;
    private readonly IDocumentManager<PayrollTaxDueNotices> _documents;
    private readonly INotificationService _notifications;
    private readonly UserManager<IUser> _users;
    private readonly IRoleService _roles;
    private readonly AdminOptions _adminOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxDueNotifier"/> class.
    /// </summary>
    /// <param name="due">Lists what is due.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="documents">What people were told already.</param>
    /// <param name="notifications">Sends the notices, when Orchard Notifications is on.</param>
    /// <param name="users">The users, when that feature is on.</param>
    /// <param name="roles">The roles, when that feature is on.</param>
    /// <param name="adminOptions">The admin's address.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollTaxDueNotifier(
        IPayrollTaxDueService due,
        IEmployerManager employers,
        ILocalClock localClock,
        IDocumentManager<PayrollTaxDueNotices> documents,
        IEnumerable<INotificationService> notifications,
        IEnumerable<UserManager<IUser>> users,
        IEnumerable<IRoleService> roles,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<PayrollTaxDueNotifier> stringLocalizer)
    {
        _due = due;
        _employers = employers;
        _localClock = localClock;
        _documents = documents;
        _notifications = notifications.LastOrDefault();
        _users = users.LastOrDefault();
        _roles = roles.LastOrDefault();
        _adminOptions = adminOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<int> NotifyAsync(CancellationToken cancellationToken = default)
    {
        if (_notifications is null)
        {
            return 0;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var notices = await _documents.GetOrCreateMutableAsync();
        var changed = false;
        var sent = 0;

        foreach (var key in notices.Told.Where(told => told.Value < today.AddMonths(-2)).Select(told => told.Key).ToList())
        {
            changed |= notices.Told.Remove(key);
        }

        foreach (var employer in await _employers.GetAllAsync(cancellationToken))
        {
            // A few days back, so a day the site was down isn't missed.
            var due = (await _due.ListAsync(employer, today.AddDays(-NoticeDays), today.AddDays(NoticeDays), cancellationToken))
                .Where(item => !notices.Told.TryGetValue(item.Key, out var told) || told != item.DueDate)
                .ToList();

            if (due.Count == 0)
            {
                continue;
            }

            var people = await PermissionHolders.ListUsersAsync(_users, _roles, PayrollPermissionTemplates.For(PayrollPermissions.ManagePayrollFilings, employer.ItemId, employer.Name));

            foreach (var person in people)
            {
                await _notifications.SendAsync(person, Message(employer, due), cancellationToken);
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
            await _documents.UpdateAsync(notices);
        }

        return sent;
    }

    private NotificationMessage Message(Employer employer, List<PayrollTaxDue> due)
    {
        var page = due.TrueForAll(item => item.IsFiling) ? "filings" : "liabilities";

        return new NotificationMessage
        {
            Type = PayrollConstants.PayrollTaxDueNotificationType,
            ReferenceId = $"{employer.ItemId}:{due[0].DueDate:yyyyMMdd}",
            Subject = S["Payroll taxes of {0} are due on {1}", employer.Name, due[0].DueDate.ToString("d", CultureInfo.CurrentCulture)],
            Summary = string.Join("; ", due.Select(item => S["{0} by {1}", item.Title, item.DueDate.ToString("d", CultureInfo.CurrentCulture)].Value)),
            TextBody = string.Join(Environment.NewLine, due.Select(item => S["{0} by {1}", item.Title, item.DueDate.ToString("d", CultureInfo.CurrentCulture)].Value)),
            Url = $"~/{_adminOptions.AdminUrlPrefix}/payroll/{page}?employerId={Uri.EscapeDataString(employer.ItemId)}",
        };
    }
}
