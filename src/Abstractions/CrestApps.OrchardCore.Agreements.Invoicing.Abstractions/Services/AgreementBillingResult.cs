using CrestApps.OrchardCore.Agreements.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// What billing an agreement came to.
/// </summary>
public sealed class AgreementBillingResult
{
    /// <summary>
    /// Gets or sets what was billed of the agreement, or <see langword="null"/> when its billing hasn't started.
    /// </summary>
    public AgreementBillingRecord Billing { get; set; }

    /// <summary>
    /// Gets the invoices made by this call.
    /// </summary>
    public List<string> InvoiceIds { get; } = [];

    /// <summary>
    /// Gets what went wrong, ready to show.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets a value indicating whether everything went well.
    /// </summary>
    public bool Succeeded
        => Errors.Count == 0;

    /// <summary>
    /// Adds what went wrong.
    /// </summary>
    /// <param name="error">The message.</param>
    /// <returns>This result.</returns>
    public AgreementBillingResult Fail(string error)
    {
        Errors.Add(error);

        return this;
    }
}
