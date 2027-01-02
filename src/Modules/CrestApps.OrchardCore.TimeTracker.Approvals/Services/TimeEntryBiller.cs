using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Keeps the billable items of posted time: each entry's items bill its minutes, and an invoiced item never changes.
/// </summary>
internal sealed class TimeEntryBiller
{
    private readonly IBillableItemManager _billableItems;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntryBiller"/> class.
    /// </summary>
    public TimeEntryBiller(
        IStringLocalizer<TimeEntryBiller> stringLocalizer,
        IBillableItemManager billableItems = null)
    {
        S = stringLocalizer;
        _billableItems = billableItems;
    }

    /// <summary>
    /// Gets whether posted time is billed: the Invoicing Billing feature is on.
    /// </summary>
    public bool Bills => _billableItems is not null;

    /// <summary>
    /// Makes, changes or withdraws the items of an entry so they bill its minutes.
    /// </summary>
    /// <param name="approval">The period.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="posting">What was posted of it before; updated.</param>
    /// <param name="minutes">The minutes to bill.</param>
    /// <param name="snapshot">The rate.</param>
    /// <param name="customer">Who pays.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task BillAsync(TimeApproval approval, TimeEntry entry, TimeEntryPosting posting, int minutes, RateSnapshot snapshot, (RecordRef Party, string Name) customer, CancellationToken cancellationToken = default)
    {
        var stored = new List<(TimePostedItem Posted, BillableItem Item)>();

        foreach (var posted in posting.Items)
        {
            stored.Add((posted, await _billableItems.FindByIdAsync(posted.ItemId, cancellationToken)));
        }

        // Withdrawn by hand since: it bills nothing any more.
        stored.RemoveAll(pair => pair.Item is null);

        var invoiced = stored.Where(pair => pair.Item.IsBilled).Sum(pair => pair.Posted.Minutes);
        var open = stored.FirstOrDefault(pair => !pair.Item.IsBilled);
        var wanted = minutes - invoiced;

        posting.CreditMinutes = wanted < 0 ? -wanted : 0;
        wanted = Math.Max(0, wanted);

        if (open.Item is not null)
        {
            if (wanted == 0)
            {
                await _billableItems.DeleteAsync(open.Item, cancellationToken);
                posting.Items.Remove(open.Posted);
            }
            else if (open.Posted.Minutes != wanted || open.Item.UnitCost != snapshot?.BillRate)
            {
                Fill(open.Item, approval, entry, wanted, snapshot);
                await _billableItems.UpdateAsync(open.Item, null, cancellationToken);
                open.Posted.Minutes = wanted;
            }

            posting.Items = [.. stored.Select(pair => pair.Posted).Where(posted => posting.Items.Contains(posted))];

            return;
        }

        posting.Items = [.. stored.Select(pair => pair.Posted)];

        if (wanted == 0 || snapshot is null || customer.Party.IsEmpty)
        {
            return;
        }

        // The first item of an entry has an id made from the entry; a later increase, once it is invoiced, its own.
        var key = posting.Items.Count == 0 ? "time:" + entry.ItemId : $"time:{entry.ItemId}:{posting.Items.Count}";
        var itemId = TimeEntryPostingService.ItemIdOf(key);
        var item = await _billableItems.FindByIdAsync(itemId, cancellationToken);
        var isNew = item is null;

        if (isNew)
        {
            item = await _billableItems.NewAsync(cancellationToken: cancellationToken);
            item.ItemId = itemId;
        }

        item.Party = new PartyRef(customer.Party.Kind, customer.Party.Id);
        item.PartyName = customer.Name;
        Fill(item, approval, entry, wanted, snapshot);

        if (isNew)
        {
            await _billableItems.CreateAsync(item, cancellationToken);
        }
        else
        {
            await _billableItems.UpdateAsync(item, null, cancellationToken);
        }

        posting.Items.Add(new TimePostedItem { ItemId = itemId, Minutes = wanted });
    }

    /// <summary>
    /// Deletes the items of a period's time, unless one is on an invoice.
    /// </summary>
    /// <param name="entries">The period's time.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why they can't be withdrawn, or <see langword="null"/> when they are.</returns>
    public async Task<string> WithdrawAsync(IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
        if (!Bills)
        {
            return null;
        }

        var found = new List<BillableItem>();

        foreach (var entry in entries)
        {
            foreach (var posted in entry.TryGet<TimeEntryPosting>(out var posting) ? posting.Items : [])
            {
                if (await _billableItems.FindByIdAsync(posted.ItemId, cancellationToken) is { } item)
                {
                    if (item.IsBilled)
                    {
                        return S["The period's time is on an invoice already, so it can't be recalled. Correct it by a reversal on the 'Time entries' page."];
                    }

                    found.Add(item);
                }
            }
        }

        foreach (var item in found)
        {
            await _billableItems.DeleteAsync(item, cancellationToken);
        }

        return null;
    }

    private void Fill(BillableItem item, TimeApproval approval, TimeEntry entry, int minutes, RateSnapshot snapshot)
    {
        var day = TimeApprovalDays.DayOf(entry.StartUtc, approval.TimeZoneId);

        item.Kind = DocumentLineKind.Time;
        item.Date = day;
        item.Description = string.IsNullOrWhiteSpace(entry.Note)
            ? S["{0} min of {1} on {2}", minutes, entry.UserName ?? entry.UserId, day.ToString("d", CultureInfo.CurrentCulture)].Value
            : S["{0} min of {1} on {2}: {3}", minutes, entry.UserName ?? entry.UserId, day.ToString("d", CultureInfo.CurrentCulture), entry.Note].Value;

        // The quantity is exact, so the invoice line comes to the item's amount: minutes / 60 x rate, rounded once.
        item.Quantity = minutes / 60m;
        item.Unit = "h";
        item.UnitCost = snapshot?.BillRate ?? 0m;
        item.MarkupPercent = 0m;
        item.Currency = snapshot?.Currency;
        item.SourceType = TimeEntryPostingService.SourceType;
        item.SourceId = entry.ItemId;

        // What billing review filters and groups by (plan M17): the record the time was logged on and its agreement.
        item.Subject = RecordRef.TryParse(entry.SourceRef, out var subject) ? subject : default;
        item.AgreementId = string.Equals(entry.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.Ordinal) ? entry.ChargedTo.Id : null;
    }
}
