using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.Payroll.Core.Models;

/// <summary>
/// The reminders sent about payroll taxes and forms that are due, so each is sent once.
/// </summary>
public sealed class PayrollTaxDueNotices : Document
{
    /// <summary>
    /// Gets or sets the due date told about, by the key of what is due.
    /// </summary>
    public Dictionary<string, DateOnly> Told { get; set; } = new(StringComparer.Ordinal);
}
