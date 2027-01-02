namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// The relationship kinds between configuration items, stored as record links (<c>IRecordLinkService</c>) from one
/// asset to another. Each kind has an inverse, the kind read from the other asset; <see cref="ConnectedTo"/> reads the
/// same both ways. The kinds are stored on every link, so they never change.
/// </summary>
public static class AssetLinkKinds
{
    /// <summary>
    /// This asset needs the linked one to work, such as an application and its database.
    /// </summary>
    public const string DependsOn = "DependsOn";

    /// <summary>
    /// The linked asset needs this one to work: the inverse of <see cref="DependsOn"/>.
    /// </summary>
    public const string DependedOnBy = "DependedOnBy";

    /// <summary>
    /// This asset runs on the linked one, such as a virtual machine on its host.
    /// </summary>
    public const string RunsOn = "RunsOn";

    /// <summary>
    /// The linked asset runs on this one: the inverse of <see cref="RunsOn"/>.
    /// </summary>
    public const string Hosts = "Hosts";

    /// <summary>
    /// This asset is connected to the linked one, such as a switch and a firewall; it reads the same both ways.
    /// </summary>
    public const string ConnectedTo = "ConnectedTo";

    /// <summary>
    /// This asset (software, a part) is installed on the linked one.
    /// </summary>
    public const string InstalledOn = "InstalledOn";

    /// <summary>
    /// The linked asset is installed on this one: the inverse of <see cref="InstalledOn"/>.
    /// </summary>
    public const string HasInstalled = "HasInstalled";

    /// <summary>
    /// This asset contains the linked one, such as a rack and its servers.
    /// </summary>
    public const string Contains = "Contains";

    /// <summary>
    /// The linked asset contains this one: the inverse of <see cref="Contains"/>.
    /// </summary>
    public const string ContainedIn = "ContainedIn";

    /// <summary>
    /// This asset is backed up by the linked one, such as a file server and its backup appliance.
    /// </summary>
    public const string BackedUpBy = "BackedUpBy";

    /// <summary>
    /// The linked asset is backed up by this one: the inverse of <see cref="BackedUpBy"/>.
    /// </summary>
    public const string BacksUp = "BacksUp";

    /// <summary>
    /// Gets every relationship kind, with its inverses, as read from either asset.
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
    [
        DependsOn, DependedOnBy, RunsOn, Hosts, ConnectedTo, InstalledOn, HasInstalled, Contains, ContainedIn, BackedUpBy, BacksUp,
    ];

    /// <summary>
    /// Gets the kinds, read from an asset, whose linked asset is impacted when that asset fails: what depends on it, runs
    /// on it, is installed on it or is inside it. Connections and backups don't carry a failure.
    /// </summary>
    public static IReadOnlyList<string> Impacting { get; } = [DependedOnBy, Hosts, HasInstalled, Contains];

    /// <summary>
    /// Gets the kinds as they are stored, each with its inverse: the kinds a person picks.
    /// </summary>
    public static IReadOnlyList<(string Kind, string InverseKind)> Stored { get; } =
    [
        (DependsOn, DependedOnBy), (RunsOn, Hosts), (ConnectedTo, ConnectedTo), (InstalledOn, HasInstalled), (Contains, ContainedIn), (BackedUpBy, BacksUp),
    ];

    /// <summary>
    /// Returns the inverse of a relationship kind: the kind the link has read from the other asset.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The inverse, or the kind itself when it isn't a relationship kind.</returns>
    public static string InverseOf(string kind)
    {
        foreach (var (stored, inverse) in Stored)
        {
            if (string.Equals(stored, kind, StringComparison.OrdinalIgnoreCase))
            {
                return inverse;
            }

            if (string.Equals(inverse, kind, StringComparison.OrdinalIgnoreCase))
            {
                return stored;
            }
        }

        return kind;
    }

    /// <summary>
    /// Returns whether a kind is a relationship between configuration items.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when it is one of <see cref="All"/>.</returns>
    public static bool IsRelationship(string kind)
        => kind is not null && All.Contains(kind, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns whether a failure of an asset impacts an asset it is linked to with a kind read from it.
    /// </summary>
    /// <param name="kind">The kind, read from the failing asset.</param>
    /// <returns><see langword="true"/> when the linked asset is impacted.</returns>
    public static bool CarriesImpact(string kind)
        => kind is not null && Impacting.Contains(kind, StringComparer.OrdinalIgnoreCase);
}
