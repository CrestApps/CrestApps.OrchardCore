namespace CrestApps.OrchardCore.Plaid.Models;

/// <summary>
/// What <c>/transfer/authorization/create</c> asks Plaid to approve: one transfer to or from one account of an item.
/// </summary>
public sealed class PlaidTransferAuthorizationRequest
{
    /// <summary>
    /// Gets or sets the access token of the item that holds the account. Never log it.
    /// </summary>
    public string AccessToken { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets <c>credit</c> to send money to the account, or <c>debit</c> to take it.
    /// </summary>
    public string Type { get; set; } = "credit";

    /// <summary>
    /// Gets or sets the network: <c>ach</c> or <c>same-day-ach</c>.
    /// </summary>
    public string Network { get; set; } = "ach";

    /// <summary>
    /// Gets or sets the amount, in dollars.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the ACH class: <c>ppd</c> for a person, <c>ccd</c> for a business.
    /// </summary>
    public string AchClass { get; set; } = "ppd";

    /// <summary>
    /// Gets or sets the legal name of the account holder.
    /// </summary>
    public string LegalName { get; set; }

    /// <summary>
    /// Gets or sets the key that makes asking again give the same authorization, at most 50 characters.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets the Plaid Ledger the money leaves from, or <see langword="null"/> for the default ledger.
    /// </summary>
    public string LedgerId { get; set; }

    /// <summary>
    /// Gets or sets the three-letter currency code.
    /// </summary>
    public string IsoCurrencyCode { get; set; } = "USD";
}

/// <summary>
/// The answer of <c>/transfer/authorization/create</c>.
/// </summary>
public sealed class PlaidTransferAuthorizationResponse
{
    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public PlaidTransferAuthorization Authorization { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the request.
    /// </summary>
    public string RequestId { get; set; }
}

/// <summary>
/// Plaid's decision on a transfer.
/// </summary>
public sealed class PlaidTransferAuthorization
{
    /// <summary>
    /// Gets or sets the authorization's id, used once by <c>/transfer/create</c> within an hour.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the decision: <c>approved</c>, <c>declined</c> or <c>user_action_required</c>.
    /// </summary>
    public string Decision { get; set; }

    /// <summary>
    /// Gets or sets why, when Plaid says.
    /// </summary>
    public PlaidTransferDecisionRationale DecisionRationale { get; set; }

    /// <summary>
    /// Gets whether the transfer may be created.
    /// </summary>
    public bool IsApproved
        => string.Equals(Decision, "approved", StringComparison.Ordinal);
}

/// <summary>
/// Why Plaid decided as it did.
/// </summary>
public sealed class PlaidTransferDecisionRationale
{
    /// <summary>
    /// Gets or sets the code, such as <c>NSF</c>, <c>RISK</c> or <c>MIGRATED_ACCOUNT_ITEM</c>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }
}

/// <summary>
/// What <c>/transfer/create</c> sends: the transfer an authorization approved.
/// </summary>
public sealed class PlaidTransferCreateRequest
{
    /// <summary>
    /// Gets or sets the access token of the item. Never log it.
    /// </summary>
    public string AccessToken { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the authorization, which is also the request's idempotency key.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets the description on the bank statement, at most 15 characters.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets up to 50 ASCII key and value pairs Plaid keeps with the transfer.
    /// </summary>
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// The answer of <c>/transfer/create</c>.
/// </summary>
public sealed class PlaidTransferResponse
{
    /// <summary>
    /// Gets or sets the transfer.
    /// </summary>
    public PlaidTransfer Transfer { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the request.
    /// </summary>
    public string RequestId { get; set; }
}

/// <summary>
/// A transfer Plaid made.
/// </summary>
public sealed class PlaidTransfer
{
    /// <summary>
    /// Gets or sets the transfer's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the status: <c>pending</c>, <c>posted</c>, <c>settled</c>, <c>funds_available</c>,
    /// <c>cancelled</c>, <c>failed</c> or <c>returned</c>.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets why it failed or was returned.
    /// </summary>
    public PlaidTransferFailureReason FailureReason { get; set; }
}

/// <summary>
/// Why a transfer failed or was returned.
/// </summary>
public sealed class PlaidTransferFailureReason
{
    /// <summary>
    /// Gets or sets the code, such as the ACH return code <c>R01</c>.
    /// </summary>
    public string FailureCode { get; set; }

    /// <summary>
    /// Gets or sets the ACH return code, which Plaid deprecated for <see cref="FailureCode"/>.
    /// </summary>
    public string AchReturnCode { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets the code, whichever field holds it.
    /// </summary>
    public string Code
        => string.IsNullOrEmpty(FailureCode) ? AchReturnCode : FailureCode;
}

/// <summary>
/// One page of <c>/transfer/event/sync</c>.
/// </summary>
public sealed class PlaidTransferEventSyncResponse
{
    /// <summary>
    /// Gets or sets the events after the id asked for, oldest first.
    /// </summary>
    public IList<PlaidTransferEvent> TransferEvents { get; set; } = [];

    /// <summary>
    /// Gets or sets whether more events follow.
    /// </summary>
    public bool? HasMore { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the request.
    /// </summary>
    public string RequestId { get; set; }
}

/// <summary>
/// Something that happened to a transfer.
/// </summary>
public sealed class PlaidTransferEvent
{
    /// <summary>
    /// Gets or sets the event's id, which only grows.
    /// </summary>
    public long EventId { get; set; }

    /// <summary>
    /// Gets or sets what happened, such as <c>posted</c>, <c>settled</c>, <c>returned</c> or <c>failed</c>.
    /// </summary>
    public string EventType { get; set; }

    /// <summary>
    /// Gets or sets the transfer; empty for a ledger sweep.
    /// </summary>
    public string TransferId { get; set; }

    /// <summary>
    /// Gets or sets <c>credit</c> or <c>debit</c>.
    /// </summary>
    public string TransferType { get; set; }

    /// <summary>
    /// Gets or sets why it failed or was returned.
    /// </summary>
    public PlaidTransferFailureReason FailureReason { get; set; }
}

/// <summary>
/// The item <c>/transfer/migrate_account</c> made from an account and routing number.
/// </summary>
public sealed class PlaidMigrateAccountResponse
{
    /// <summary>
    /// Gets or sets the item's access token. Never log it.
    /// </summary>
    public string AccessToken { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets Plaid's id of the request.
    /// </summary>
    public string RequestId { get; set; }
}
