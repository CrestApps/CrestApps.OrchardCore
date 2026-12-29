using CrestApps.OrchardCore.AccountingSync.Services;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// What one try of a sync log entry came to.
/// </summary>
public sealed class AccountingSyncStep
{
    private AccountingSyncStep(AccountingSyncStepOutcome outcome)
    {
        Outcome = outcome;
    }

    /// <summary>
    /// Gets how the try ended.
    /// </summary>
    public AccountingSyncStepOutcome Outcome { get; }

    /// <summary>
    /// Gets the id of the record at the accounting package, when one was created.
    /// </summary>
    public string ExternalId { get; private init; }

    /// <summary>
    /// Gets the number the accounting package gave the record.
    /// </summary>
    public string ExternalNumber { get; private init; }

    /// <summary>
    /// Gets the amount the entry carried, when it changed: the payments recorded, for a payment check.
    /// </summary>
    public decimal? Amount { get; private init; }

    /// <summary>
    /// Gets the site's invoices the payments of a payment check are recorded on.
    /// </summary>
    public IList<string> InvoiceIds { get; private init; }

    /// <summary>
    /// Gets what the try did, in words.
    /// </summary>
    public string Message { get; private init; }

    /// <summary>
    /// Gets why the try failed or waits.
    /// </summary>
    public string Error { get; private init; }

    /// <summary>
    /// Gets whether a failed try may succeed later.
    /// </summary>
    public bool CanRetry { get; private init; }

    /// <summary>
    /// Returns a try that did what the entry asks.
    /// </summary>
    /// <param name="message">What it did.</param>
    /// <param name="externalId">The id of the record at the accounting package.</param>
    /// <param name="externalNumber">The number the accounting package gave the record.</param>
    /// <param name="amount">The amount the entry carries now.</param>
    /// <param name="invoiceIds">The site's invoices the payments of a payment check are recorded on.</param>
    /// <returns>The step.</returns>
    public static AccountingSyncStep Done(string message, string externalId = null, string externalNumber = null, decimal? amount = null, IList<string> invoiceIds = null)
        => new(AccountingSyncStepOutcome.Done) { Message = message, ExternalId = externalId, ExternalNumber = externalNumber, Amount = amount, InvoiceIds = invoiceIds };

    /// <summary>
    /// Returns a try that could not start, such as for a missing mapping: the entry waits without using up an attempt.
    /// </summary>
    /// <param name="reason">Why it waits.</param>
    /// <returns>The step.</returns>
    public static AccountingSyncStep Wait(string reason)
        => new(AccountingSyncStepOutcome.Wait) { Error = reason };

    /// <summary>
    /// Returns a failed try.
    /// </summary>
    /// <param name="error">Why it failed.</param>
    /// <param name="canRetry">Whether trying again later may succeed.</param>
    /// <returns>The step.</returns>
    public static AccountingSyncStep Fail(string error, bool canRetry)
        => new(AccountingSyncStepOutcome.Failed) { Error = error, CanRetry = canRetry };

    /// <summary>
    /// Returns the step of a failed call to the accounting package.
    /// </summary>
    /// <param name="result">The call's result.</param>
    /// <returns>The step.</returns>
    public static AccountingSyncStep Fail(AccountingCallResult result)
        => Fail(result?.Error ?? "The accounting package gave no answer.", result?.CanRetry ?? true);
}

/// <summary>
/// How a try of a sync log entry ended.
/// </summary>
public enum AccountingSyncStepOutcome
{
    /// <summary>
    /// The entry is done.
    /// </summary>
    Done,

    /// <summary>
    /// The entry waits for something to be set up, without using up an attempt.
    /// </summary>
    Wait,

    /// <summary>
    /// The try failed.
    /// </summary>
    Failed,
}
