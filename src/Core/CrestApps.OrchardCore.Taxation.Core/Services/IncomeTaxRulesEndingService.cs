using System.Globalization;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Documents;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Finds the income tax rules that end with nothing after them, for the payers registered on the site.
/// </summary>
public sealed class IncomeTaxRulesEndingService : IIncomeTaxRulesEndingService
{
    /// <summary>
    /// How many days before the last pay date people are told.
    /// </summary>
    public const int NoticeDays = 45;

    private readonly IIncomeTaxRuleManager _rules;
    private readonly IEnumerable<IIncomeTaxPayerSource> _payers;
    private readonly ILocalClock _localClock;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRulesEndingService"/> class.
    /// </summary>
    /// <param name="rules">The income tax rules.</param>
    /// <param name="payers">Who needs them.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="services">The services, for recipes, users and notifications when those features are on.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxRulesEndingService(
        IIncomeTaxRuleManager rules,
        IEnumerable<IIncomeTaxPayerSource> payers,
        ILocalClock localClock,
        IServiceProvider services,
        IStringLocalizer<IncomeTaxRulesEndingService> stringLocalizer)
    {
        _rules = rules;
        _payers = payers;
        _localClock = localClock;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxRuleEnding>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!_payers.Any())
        {
            return [];
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var ending = new List<IncomeTaxRuleEnding>();

        foreach (var versions in (await _rules.ListAsync(cancellationToken))
            .Where(rule => rule.Enabled && !string.IsNullOrEmpty(rule.TaxCode))
            .GroupBy(rule => rule.TaxCode, StringComparer.OrdinalIgnoreCase))
        {
            if (LastCovered([.. versions], today) is not { EffectiveTo: { } lastDay, EndsForGood: false } last
                || lastDay > today.AddDays(NoticeDays)
                || !await IsNeededAsync(last, lastDay.AddDays(1), cancellationToken))
            {
                continue;
            }

            var recipe = _services.GetService<IIncomeTaxRuleRecipeFinder>() is { } finder
                ? await finder.FindAsync(last.TaxCode, lastDay.AddDays(1), cancellationToken)
                : null;

            ending.Add(new IncomeTaxRuleEnding(last.TaxCode, last.Name, last.Jurisdiction, lastDay, recipe));
        }

        return [.. ending.OrderBy(rule => rule.LastDay).ThenBy(rule => rule.TaxCode, StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public async Task<int> NotifyAsync(CancellationToken cancellationToken = default)
    {
        if (_services.GetService<INotificationService>() is not { } notifications)
        {
            return 0;
        }

        var documents = _services.GetRequiredService<IDocumentManager<IncomeTaxRulesEndingNotices>>();
        var notices = await documents.GetOrCreateMutableAsync();
        var ending = (await ListAsync(cancellationToken))
            .Where(rule => !notices.LastDays.TryGetValue(rule.TaxCode, out var told) || told != rule.LastDay)
            .ToList();

        if (ending.Count == 0)
        {
            return 0;
        }

        var message = Message(ending);
        var people = await PermissionHolders.ListUsersAsync(_services, TaxationPermissions.ManageIncomeTaxRules);
        var sent = 0;

        foreach (var user in people)
        {
            await notifications.SendAsync(user, message, cancellationToken);
            sent++;
        }

        // Nobody to tell yet: the next run tries again.
        if (sent > 0)
        {
            foreach (var rule in ending)
            {
                notices.LastDays[rule.TaxCode] = rule.LastDay;
            }

            await documents.UpdateAsync(notices);
        }

        return sent;
    }

    private NotificationMessage Message(List<IncomeTaxRuleEnding> ending)
    {
        var day = ending[0].LastDay.ToString("d", CultureInfo.CurrentCulture);
        var lines = ending
            .GroupBy(rule => (rule.LastDay, rule.RecipeName))
            .Select(group =>
            {
                var codes = string.Join(", ", group.Select(rule => rule.TaxCode));
                var lastDay = group.Key.LastDay.ToString("d", CultureInfo.CurrentCulture);

                return group.Key.RecipeName is null
                    ? S["{0} (last day {1}): add a version of each rule from the next day.", codes, lastDay].Value
                    : S["{0} (last day {1}): add the rules of '{2}' on 'Payroll tax updates'.", codes, lastDay, group.Key.RecipeName].Value;
            });
        var prefix = _services.GetService<IOptions<AdminOptions>>()?.Value.AdminUrlPrefix ?? "Admin";

        return new NotificationMessage
        {
            Type = TaxationConstants.TaxRulesEndingNotificationType,
            ReferenceId = ending[0].LastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Subject = S["Income tax rules end on {0}", day],
            Summary = S["A pay run with a later pay date stops until the rules of the next days are added: {0}.", string.Join(", ", ending.Select(rule => rule.TaxCode))],
            TextBody = string.Join(Environment.NewLine, lines),
            Url = "~/" + prefix + (ending.Exists(rule => rule.RecipeName is not null) ? "/taxation/payroll-tax-updates" : "/taxation/income-tax-rules"),
        };
    }

    private async Task<bool> IsNeededAsync(IncomeTaxRule rule, DateOnly payDate, CancellationToken cancellationToken)
    {
        foreach (var payer in _payers)
        {
            if (await payer.NeedsAsync(rule, payDate, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    // The version whose last day is the first with no version for the day after it, from today on. A tax that hasn't
    // started has none, and one that ended before today is its last version.
    private static IncomeTaxRule LastCovered(List<IncomeTaxRule> versions, DateOnly today)
    {
        var day = today;
        IncomeTaxRule last = null;

        while (versions.Where(rule => rule.AppliesOn(day)).OrderByDescending(rule => rule.EffectiveTo ?? DateOnly.MaxValue).FirstOrDefault() is { } current)
        {
            if (current.EffectiveTo is null)
            {
                return current;
            }

            last = current;
            day = current.EffectiveTo.Value.AddDays(1);
        }

        return last ?? versions.Where(rule => rule.EffectiveTo < today).MaxBy(rule => rule.EffectiveTo);
    }
}
