namespace CrestApps.OrchardCore.Checkout.Core.Models;

/// <summary>
/// Why a checkout failed, kept on the checkout so that whoever asks again is told the same.
/// </summary>
internal sealed class CheckoutFailure
{
    /// <summary>
    /// Gets or sets the reason, suitable for showing to the customer.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets whether every handler did what follows the failure, such as letting go of what the checkout held. It is
    /// saved together with that work, so it stays <see langword="false"/> when the work was rolled back. All handlers then run
    /// again when <see cref="Services.CheckoutAnswers"/> next answers that the checkout failed, and only then.
    /// </summary>
    public bool IsFinished { get; set; }
}
