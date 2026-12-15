using System.Security.Cryptography;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.MailingLists.Models;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// The wording a list's current consent text version was given for, kept in the list's properties as a hash, so a new
/// wording is a new version however the list is saved: from the editor, a recipe or code.
/// </summary>
public sealed class MailingListConsentTextMarker
{
    /// <summary>
    /// Gets or sets the hash of the wording, or an empty text when the list had none.
    /// </summary>
    public string TextHash { get; set; }

    /// <summary>
    /// Reads the wording the list's current version was given for, before a save applies new values (a recipe may send the
    /// list's properties without this marker). Returns <see langword="null"/> when it isn't known.
    /// </summary>
    /// <param name="list">The list as it is before the save applies new values.</param>
    internal static string Before(MailingList list)
    {
        ArgumentNullException.ThrowIfNull(list);

        if (list.TryGet<MailingListConsentTextMarker>(out var marker) && marker is not null)
        {
            return marker.TextHash ?? string.Empty;
        }

        return list.ConsentText is null || list.ConsentTextVersion > 0 ? Hash(list.ConsentText) : null;
    }

    /// <summary>
    /// Gives a list's consent text a new version when its wording changed since the version it has was given, and
    /// version 1 to a first wording. A list deployed from another site, with its marker, keeps the version it came with.
    /// </summary>
    /// <param name="list">The list being saved, with its new values.</param>
    /// <param name="before">The wording read with <see cref="Before"/> before the new values were applied.</param>
    internal static void Apply(MailingList list, string before = null)
    {
        ArgumentNullException.ThrowIfNull(list);

        var hash = Hash(list.ConsentText);
        var reference = list.TryGet<MailingListConsentTextMarker>(out var marker) && marker is not null
            ? marker.TextHash ?? string.Empty
            : before;

        if (reference is not null)
        {
            if (!string.Equals(reference, hash, StringComparison.Ordinal))
            {
                list.ConsentTextVersion++;
            }
        }
        else if (list.ConsentText is not null && list.ConsentTextVersion == 0)
        {
            list.ConsentTextVersion = 1;
        }

        list.Put(new MailingListConsentTextMarker { TextHash = hash });
    }

    /// <summary>
    /// Keeps a list's consent text version from going back, as when a list is deployed from a site where its wording is at
    /// an earlier version: the list keeps the version it had for the same wording, or takes the next one for a new wording,
    /// so one version never names two wordings.
    /// </summary>
    /// <param name="list">The list being saved, after <see cref="Apply"/>.</param>
    /// <param name="versionBefore">The version the list had before the save.</param>
    /// <param name="before">The wording read with <see cref="Before"/> before the new values were applied.</param>
    internal static void KeepFromGoingBack(MailingList list, int versionBefore, string before)
    {
        ArgumentNullException.ThrowIfNull(list);

        if (list.ConsentTextVersion >= versionBefore)
        {
            return;
        }

        list.ConsentTextVersion = before is not null && string.Equals(before, Hash(list.ConsentText), StringComparison.Ordinal)
            ? versionBefore
            : versionBefore + 1;
    }

    /// <summary>
    /// Marks the wording a list has before an editor changes it, for a list saved before its versions were tracked this
    /// way, so the change is seen as a new version.
    /// </summary>
    /// <param name="list">The list as it was loaded.</param>
    internal static void MarkIfMissing(MailingList list)
    {
        ArgumentNullException.ThrowIfNull(list);

        if ((!list.TryGet<MailingListConsentTextMarker>(out var marker) || marker is null) && (list.ConsentText is null || list.ConsentTextVersion > 0))
        {
            list.Put(new MailingListConsentTextMarker { TextHash = Hash(list.ConsentText) });
        }
    }

    // An empty hash stands for no wording.
    private static string Hash(string text)
        => text is null ? string.Empty : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
