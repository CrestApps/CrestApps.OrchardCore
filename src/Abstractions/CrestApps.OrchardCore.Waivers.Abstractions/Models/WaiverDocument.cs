using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// A waiver or consent document people sign, such as a liability waiver, a media consent or a code of conduct. Its text
/// is kept in versions: a new version can ask everyone who signed an earlier one to sign again, and a re-sign interval
/// asks for a new signature every season or every few months. Other modules keep their own settings in its
/// <c>Properties</c> and add their editors through display drivers.
/// </summary>
public sealed class WaiverDocument : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the name, such as "Liability waiver".
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a short description shown to the people asked to sign it.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether it is in use. A retired document is no longer offered for signing, and no one is asked to
    /// sign it.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Gets or sets whether only the features that need it ask for it, such as the terms a buyer accepts at checkout.
    /// Nobody is asked to sign it on the page of their waivers, and a check that names no document leaves it out.
    /// </summary>
    public bool AskOnlyWhereNeeded { get; set; }

    /// <summary>
    /// Gets or sets the ways a person may sign it. At least one is set.
    /// </summary>
    public WaiverSignatureMethods SignatureMethods { get; set; } = WaiverSignatureMethods.Typed | WaiverSignatureMethods.Drawn;

    /// <summary>
    /// Gets or sets whether a parent or guardian may sign it for someone in their care, such as a child.
    /// </summary>
    public bool AllowSigningOnBehalf { get; set; }

    /// <summary>
    /// Gets or sets how often a signature must be given again.
    /// </summary>
    public WaiverResignInterval ResignInterval { get; set; } = new();

    /// <summary>
    /// Gets or sets the published versions of the text, oldest first. The last one is the version people sign.
    /// </summary>
    public IList<WaiverDocumentVersion> Versions { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the version people sign now: the last one published, or <see langword="null"/> before the first.
    /// </summary>
    /// <returns>The current version.</returns>
    public WaiverDocumentVersion GetCurrentVersion()
        => Versions is { Count: > 0 } versions ? versions[^1] : null;

    /// <summary>
    /// Gets a version by its number.
    /// </summary>
    /// <param name="number">The version number.</param>
    /// <returns>The version, or <see langword="null"/>.</returns>
    public WaiverDocumentVersion GetVersion(int number)
        => Versions?.FirstOrDefault(version => version.Number == number);

    /// <summary>
    /// Gets whether people can sign it now: it is active and has a published version.
    /// </summary>
    /// <returns><see langword="true"/> when it can be signed.</returns>
    public bool CanBeSigned()
        => IsActive && GetCurrentVersion() is not null;
}
