using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// What the checkout engine records about payments that went wrong: a payment issue an operator has to finish by hand,
/// and a declined card for the card-testing protection. Either is absent when its feature is off.
/// </summary>
public sealed class CheckoutPaymentRecorders
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CheckoutPaymentRecorders"/> class.
    /// </summary>
    /// <param name="issues">Records a payment an operator has to look at, such as a refund that failed.</param>
    /// <param name="declines">Counts a declined card payment for the card-testing protection.</param>
    public CheckoutPaymentRecorders(IPaymentIssueRecorder issues = null, IPaymentDeclineRecorder declines = null)
    {
        Issues = issues;
        Declines = declines;
    }

    /// <summary>
    /// Gets the recorder of payment issues, or <see langword="null"/> when the host has no payment issue store.
    /// </summary>
    public IPaymentIssueRecorder Issues { get; }

    /// <summary>
    /// Gets the recorder of declined cards, or <see langword="null"/> when the card-testing protection is off.
    /// </summary>
    public IPaymentDeclineRecorder Declines { get; }
}
