namespace CrestApps.OrchardCore.Payments;

/// <summary>
/// Why a payment was not taken, in terms of what can be done about it. A provider maps its own codes (a card's decline
/// code, a bank debit's return code) to one of these, and the retry policy, the notices and the reports read the kind
/// instead of the code. The kind is an open string, so a provider module may add its own; an unknown kind, or none, is
/// handled like <see cref="Retryable"/>.
/// </summary>
public static class PaymentFailureKinds
{
    /// <summary>
    /// The payment was refused this time and may go through later, such as a declined card or an account without enough
    /// money in it. It is charged again on the debt's retry schedule.
    /// </summary>
    public const string Retryable = "Retryable";

    /// <summary>
    /// The payment method can't be charged any more, such as a closed account or an account number that doesn't exist.
    /// It is not charged again; the payer is asked to pay another way.
    /// </summary>
    public const string MethodInvalid = "MethodInvalid";

    /// <summary>
    /// The payer took back the permission to charge the payment method, or says they never gave it. It is not charged
    /// again; the payer is asked to pay another way.
    /// </summary>
    public const string AuthorizationRevoked = "AuthorizationRevoked";
}
