namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// An absence: a whole day (<see cref="Date"/> alone), some minutes of a day (<see cref="Date"/> and
/// <see cref="Minutes"/>), or a span of time (<see cref="StartUtc"/> and <see cref="EndUtc"/>).
/// </summary>
public sealed class CapacityAbsence
{
    /// <summary>
    /// Gets or sets the local date, for a whole or partial day.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes away on <see cref="Date"/>; <see langword="null"/> is the whole day.
    /// </summary>
    public int? Minutes { get; set; }

    /// <summary>
    /// Gets or sets the start of a timed absence.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of a timed absence.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets whether the absence takes the whole day.
    /// </summary>
    public bool IsWholeDay => Date.HasValue && !Minutes.HasValue;

    /// <summary>
    /// Gets whether the absence is a span of time.
    /// </summary>
    public bool IsTimed => StartUtc.HasValue && EndUtc.HasValue;
}
