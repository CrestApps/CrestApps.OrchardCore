namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// What a change to a recurring agreement would charge today, in major currency units.
/// </summary>
public sealed class RecurringChangePreview
{
    /// <summary>
    /// Gets or sets a value indicating whether the provider could tell.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets what is charged for the new terms.
    /// </summary>
    public decimal Charge { get; set; }

    /// <summary>
    /// Gets or sets what is given back for the time already paid for, as a positive amount.
    /// </summary>
    public decimal Credit { get; set; }

    /// <summary>
    /// Gets or sets what is taken from the payment method today.
    /// </summary>
    public decimal DueNow { get; set; }

    /// <summary>
    /// Gets or sets why the provider could not tell.
    /// </summary>
    public string ErrorMessage { get; set; }

    /// <summary>
    /// Creates a failed preview.
    /// </summary>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>The failed preview.</returns>
    public static RecurringChangePreview Failure(string errorMessage)
        => new() { ErrorMessage = errorMessage };
}
