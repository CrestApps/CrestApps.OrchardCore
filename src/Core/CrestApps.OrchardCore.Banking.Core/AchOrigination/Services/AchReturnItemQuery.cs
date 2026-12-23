using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// What a page of returns and notices of change shows.
/// </summary>
public sealed class AchReturnItemQuery
{
    /// <summary>
    /// Gets or sets part of a name, or a trace number or code.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets what the bank sent back, or <see langword="null"/> for all.
    /// </summary>
    public AchReturnItemKind? Kind { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for all.
    /// </summary>
    public AchReturnItemStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the file the entries were sent in, or <see langword="null"/> for all.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the sources the person may see.
    /// </summary>
    public SourceAccessFilter Access { get; set; } = SourceAccessFilter.Unrestricted;
}
