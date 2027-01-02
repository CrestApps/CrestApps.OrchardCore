using System.Globalization;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// What a payment at Stripe says about the payment attempt here, so it is found again when this site lost its record of it,
/// such as after it was restored from a backup. It holds identifiers and the amount, and nothing about the payer.
/// </summary>
internal static class StripeAttemptMetadata
{
    /// <summary>
    /// The key of the attempt.
    /// </summary>
    public const string AttemptId = "checkout_attempt_id";

    /// <summary>
    /// The key of the checkout session.
    /// </summary>
    public const string SessionId = "checkout_session_id";

    /// <summary>
    /// The key of the kind of thing that is paid.
    /// </summary>
    public const string ReferenceType = "checkout_reference_type";

    /// <summary>
    /// The key of the thing that is paid.
    /// </summary>
    public const string ReferenceId = "checkout_reference_id";

    /// <summary>
    /// The key of the amount without a surcharge.
    /// </summary>
    public const string Amount = "checkout_amount";

    /// <summary>
    /// Describes an attempt.
    /// </summary>
    /// <param name="attempt">The attempt.</param>
    /// <param name="more">What else to say.</param>
    /// <returns>The metadata.</returns>
    public static Dictionary<string, string> Create(PaymentAttempt attempt, params (string Key, string Value)[] more)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AttemptId] = attempt.ItemId,
            [SessionId] = attempt.SessionId,
            [Amount] = (attempt.ExpectedAmount + attempt.ExpectedTaxAmount).ToString(CultureInfo.InvariantCulture),
        };

        if (!string.IsNullOrEmpty(attempt.ReferenceType) && !string.IsNullOrEmpty(attempt.ReferenceId))
        {
            metadata[ReferenceType] = attempt.ReferenceType;
            metadata[ReferenceId] = attempt.ReferenceId;
        }

        foreach (var (key, value) in more)
        {
            metadata[key] = value;
        }

        return metadata;
    }
}
