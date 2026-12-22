namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// The answer to reported amounts.
/// </summary>
/// <param name="Succeeded">Whether they were right, and the account is verified.</param>
/// <param name="TriesLeft">How often they may still be reported.</param>
/// <param name="Message">What the person should know when they were not accepted.</param>
public sealed record BankAccountCheckResult(bool Succeeded, int TriesLeft, string Message = null);
