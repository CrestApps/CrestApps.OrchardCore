using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Something to put on an invoice.
/// </summary>
/// <param name="Charge">What is written down once it is billed.</param>
/// <param name="PlanKey">The recurring plan it belongs to, or <see langword="null"/>.</param>
/// <param name="ProductId">The product, or <see langword="null"/>.</param>
/// <param name="UnitPrice">The price of one, when the quantity times it gives the amount to the cent.</param>
/// <param name="Unit">What the quantity counts, such as hours.</param>
/// <param name="Note">What explains the amount, or <see langword="null"/>.</param>
internal sealed record AgreementBillingItem(AgreementBillingCharge Charge, string PlanKey, string ProductId, decimal UnitPrice, string Unit, string Note)
{
    /// <summary>
    /// Gets the recurring line as it was agreed, or <see langword="null"/> for anything else.
    /// </summary>
    public AgreementAddition Terms { get; init; }
}

/// <summary>
/// Days that were billed and no longer run.
/// </summary>
/// <param name="Key">What was billed.</param>
/// <param name="Description">What it says.</param>
/// <param name="Amount">The amount too much, above zero.</param>
/// <param name="DueDate">The day it was found.</param>
internal sealed record AgreementBillingCredit(string Key, string Description, decimal Amount, DateOnly DueDate);

/// <summary>
/// What an agreement has to bill on a day.
/// </summary>
internal sealed class AgreementBillingDue
{
    /// <summary>
    /// Gets what to put on an invoice.
    /// </summary>
    public List<AgreementBillingItem> Items { get; } = [];

    /// <summary>
    /// Gets what to write down without billing it: a period that comes to nothing, so its quantity stays, and days that run
    /// after all once their amount was let go.
    /// </summary>
    public List<AgreementBillingCharge> Nothing { get; } = [];

    /// <summary>
    /// Gets what the agreement comes to and isn't billed, and why.
    /// </summary>
    public List<AgreementBillingSkipped> Skipped { get; } = [];

    /// <summary>
    /// Gets what to credit.
    /// </summary>
    public List<AgreementBillingCredit> Credits { get; } = [];

    /// <summary>
    /// Gets what can't be billed and why, ready to show.
    /// </summary>
    public List<string> Problems { get; } = [];

    /// <summary>
    /// Adds something that isn't billed.
    /// </summary>
    /// <param name="description">What it is.</param>
    /// <param name="dueDate">The day it was due.</param>
    /// <param name="reason">Why it isn't billed.</param>
    /// <param name="hours">The hours past what is included, or <see langword="null"/> when it isn't about hours.</param>
    public void Skip(string description, DateOnly dueDate, AgreementBillingSkipReason reason, decimal? hours = null)
    {
        if (Skipped.Find(skipped => skipped.Description == description && skipped.Reason == reason && skipped.Hours.HasValue == hours.HasValue) is not { } known)
        {
            Skipped.Add(new AgreementBillingSkipped { Description = description, Reason = reason, Hours = hours, Count = 1, LastDueDate = dueDate });

            return;
        }

        known.Count++;
        known.Hours += hours;
        known.LastDueDate = dueDate > known.LastDueDate ? dueDate : known.LastDueDate;
    }
}
