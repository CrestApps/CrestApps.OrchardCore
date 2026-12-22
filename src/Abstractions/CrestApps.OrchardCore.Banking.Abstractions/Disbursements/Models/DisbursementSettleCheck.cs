namespace CrestApps.OrchardCore.Banking.Disbursements.Models;

/// <summary>
/// What is known about the money of a released batch before the batch is recorded as paid.
/// </summary>
/// <param name="Problem">Why the batch can't be recorded as paid, or <see langword="null"/>.</param>
/// <param name="SentUtc">When the batch went to the bank, when that is known and later than its release.</param>
/// <param name="LockKey">The lock that what the bank answers about the batch is recorded under, or
/// <see langword="null"/>. The batch is recorded as paid while it is held, so a payment returned or a file rejected at the
/// same moment is never recorded as paid.</param>
public sealed record DisbursementSettleCheck(string Problem = null, DateTime? SentUtc = null, string LockKey = null);
