using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// An answer of a database of reassigned numbers, kept so that the same question isn't paid for twice.
/// </summary>
public sealed class ReassignedNumberRecord
{
    /// <summary>
    /// Gets or sets the document's id.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the number in E.164 form.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the day the question was about: was the number given up after it?
    /// </summary>
    public DateOnly Since { get; set; }

    /// <summary>
    /// Gets or sets the answer.
    /// </summary>
    public ReassignedNumberAnswer Answer { get; set; }

    /// <summary>
    /// Gets or sets when it was given (UTC).
    /// </summary>
    public DateTime AskedUtc { get; set; }
}
