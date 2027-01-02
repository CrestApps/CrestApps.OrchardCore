using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// How late what an open invoice still owes is. An invoice paid in parts is owed by the day of each part that is left,
/// so a part that is late shows as late while the last one isn't due yet. The aging report and the statements of a customer
/// both use it.
/// </summary>
public static class InvoiceAging
{
    /// <summary>
    /// The number of buckets: not due, 1 to 30, 31 to 60, 61 to 90 and over 90 days late.
    /// </summary>
    public const int BucketCount = 5;

    /// <summary>
    /// Splits what an invoice still owes by the day it is due on, the oldest first. Each part owes what its own
    /// ledger payment does. Where that isn't known, the money received and the credits pay the earliest parts. Anything above
    /// the parts is owed with the first of those left.
    /// </summary>
    /// <param name="invoice">The open invoice.</param>
    /// <param name="today">The day it is counted on, used when the invoice has no due date and no issue date.</param>
    /// <returns>Each day with what is owed for it, or nothing when the invoice owes nothing.</returns>
    public static IReadOnlyList<(DateOnly Due, decimal Amount)> OwedByDay(Invoice invoice, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var owed = new List<(DateOnly Due, decimal Amount)>();
        var left = invoice.AmountDue;
        var parts = (invoice.Schedule ?? []).Where(part => part.IssuedAmount > 0m).OrderByDescending(part => part.DueDate).ToArray();
        var areFollowed = parts.All(part => part.OutstandingAmount.HasValue);

        foreach (var part in parts)
        {
            if (left <= 0m)
            {
                break;
            }

            var amount = Math.Min(left, areFollowed ? part.OutstandingAmount.Value : part.IssuedAmount);

            if (amount <= 0m)
            {
                continue;
            }

            owed.Insert(0, (part.DueDate, amount));
            left -= amount;
        }

        if (left > 0m)
        {
            if (owed.Count > 0)
            {
                owed[0] = (owed[0].Due, owed[0].Amount + left);
            }
            else
            {
                owed.Add((invoice.DueDate ?? invoice.IssueDate ?? today, left));
            }
        }

        return owed;
    }

    /// <summary>
    /// Returns the day an invoice falls due on: of one issued in parts, the day of the oldest part still owed.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The day, or <see langword="null"/> when the invoice has no due date.</returns>
    public static DateOnly? DueDate(Invoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        return invoice.AmountDue > 0m && invoice.Schedule?.Any(part => part.IssuedAmount > 0m) == true
            ? OwedByDay(invoice, default)[0].Due
            : invoice.DueDate;
    }

    /// <summary>
    /// Returns the bucket of an amount due on a day.
    /// </summary>
    /// <param name="due">The day it is due on.</param>
    /// <param name="today">The day it is counted on.</param>
    /// <returns>The bucket, from zero for what is not late to four for what is over 90 days late.</returns>
    public static int Bucket(DateOnly due, DateOnly today)
        => (today.DayNumber - due.DayNumber) switch
        {
            <= 0 => 0,
            <= 30 => 1,
            <= 60 => 2,
            <= 90 => 3,
            _ => 4,
        };
}
