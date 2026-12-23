namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// What moving the sent debits along did.
/// </summary>
/// <param name="Settling">How many reached the day the money moves.</param>
/// <param name="Cleared">How many cleared.</param>
/// <param name="Stopped">How many were stopped before their bank file was sent.</param>
public readonly record struct BankDebitAdvanceResult(int Settling, int Cleared, int Stopped);
