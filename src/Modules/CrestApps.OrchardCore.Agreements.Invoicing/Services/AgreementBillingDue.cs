using CrestApps.OrchardCore.Agreements.Invoicing.Models;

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
internal sealed record AgreementBillingItem(AgreementBillingCharge Charge, string PlanKey, string ProductId, decimal UnitPrice, string Unit, string Note);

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
    /// Gets what isn't billed because it was due before the first day billed.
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
    /// Adds something that was due before the first day billed.
    /// </summary>
    /// <param name="description">What it is.</param>
    /// <param name="dueDate">The day it was due.</param>
    public void Skip(string description, DateOnly dueDate)
    {
        if (Skipped.Find(skipped => skipped.Description == description) is not { } known)
        {
            Skipped.Add(new AgreementBillingSkipped { Description = description, Count = 1, LastDueDate = dueDate });

            return;
        }

        known.Count++;
        known.LastDueDate = dueDate > known.LastDueDate ? dueDate : known.LastDueDate;
    }
}
