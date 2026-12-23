using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// What the recurring lines of an agreement will be invoiced at.
/// </summary>
public sealed class AgreementBillingForecast
{
    /// <summary>
    /// Gets why it can't be worked out, ready to show; empty when it was.
    /// </summary>
    public IList<string> Problems { get; } = [];

    /// <summary>
    /// Gets the charges, in the order they fall due.
    /// </summary>
    public IList<AgreementBillingForecastCharge> Charges { get; } = [];

    /// <summary>
    /// Gets each recurring line as an invoice of whole periods has it, with its taxes, by the ID of the agreement's line. A
    /// line whose count is nothing today is there with a quantity of zero.
    /// </summary>
    public IDictionary<string, DocumentLine> WholePeriods { get; } = new Dictionary<string, DocumentLine>(StringComparer.Ordinal);
}
