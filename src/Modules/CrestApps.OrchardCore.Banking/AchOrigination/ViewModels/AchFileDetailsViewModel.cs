using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The page of one ACH file.
/// </summary>
public class AchFileDetailsViewModel
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    public AchOriginatedFile File { get; set; }

    /// <summary>
    /// Gets or sets the file's cards, which other modules add to with a display driver.
    /// </summary>
    public IShape Shape { get; set; }

    /// <summary>
    /// Gets or sets the entries of the page.
    /// </summary>
    public AdminListContext<AchOriginatedEntry> Entries { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may download the file.
    /// </summary>
    public bool CanDownload { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may send the file and record what the bank did with it.
    /// </summary>
    public bool CanTransmit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether something is sending the file now, so nobody can say yet that it did not
    /// arrive.
    /// </summary>
    public bool IsBeingSent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the bank may have the file, so its download asks first.
    /// </summary>
    public bool MayBeAtBank { get; set; }

    /// <summary>
    /// Gets or sets why the site can't send a file that waits, or <see langword="null"/>.
    /// </summary>
    public string CannotSendReason { get; set; }

    /// <summary>
    /// Gets or sets the name of the way the site sends the file by itself, if any.
    /// </summary>
    public string TransportName { get; set; }
}
