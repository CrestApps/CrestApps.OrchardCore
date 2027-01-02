using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// What posting a period did.
/// </summary>
public sealed class TimePostingResult
{
    /// <summary>
    /// Gets or sets the minutes billed, by entry: only the entries with billed minutes.
    /// </summary>
    public IReadOnlyDictionary<string, int> BilledMinutes { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the entries rated, by entry: the bill rate of their snapshot.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> BillRates { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets why posting failed, one of <see cref="TimeApprovalErrors"/> or a posting error, or
    /// <see langword="null"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets what went wrong, for people.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether posting succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
