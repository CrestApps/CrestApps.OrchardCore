using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Finds the answers about a number, and those past their time.
/// </summary>
public sealed class ReassignedNumberIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the number in E.164 form.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets when the answer was given (UTC).
    /// </summary>
    public DateTime AskedUtc { get; set; }
}
