namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// A late fee that is due on an invoice and was not charged yet.
/// </summary>
/// <param name="Policy">The policy that charges it.</param>
/// <param name="Step">Which fee of the policy on the invoice it is, from 1.</param>
/// <param name="Amount">The fee in the invoice's currency, before tax.</param>
/// <param name="Owed">What the invoice still owes, which a percentage is taken of.</param>
public sealed record LateFeeDue(LateFeePolicy Policy, int Step, decimal Amount, decimal Owed);
