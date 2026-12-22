using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// What a page of the file registry shows.
/// </summary>
public sealed class AchOriginatedFileQuery
{
    /// <summary>
    /// Gets or sets part of a file name, or the trace number of an entry.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the originator profile, or <see langword="null"/> for all.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for all.
    /// </summary>
    public AchFileStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the sources the person may see.
    /// </summary>
    public SourceAccessFilter Access { get; set; } = SourceAccessFilter.Unrestricted;
}
