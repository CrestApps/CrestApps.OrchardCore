using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Eft.Models;

/// <summary>
/// A written file, or everything that keeps it from being written.
/// </summary>
public sealed class Cpa005FileResult
{
    /// <summary>
    /// Gets or sets the file, or <see langword="null"/> when there are errors.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets the total of the credits.
    /// </summary>
    public decimal CreditTotal { get; set; }

    /// <summary>
    /// Gets or sets the total of the debits.
    /// </summary>
    public decimal DebitTotal { get; set; }

    /// <summary>
    /// Gets or sets what is wrong.
    /// </summary>
    public IReadOnlyList<LocalizedString> Errors { get; set; } = [];

    /// <summary>
    /// Gets a value indicating whether the file was written.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && Content is not null;
}
