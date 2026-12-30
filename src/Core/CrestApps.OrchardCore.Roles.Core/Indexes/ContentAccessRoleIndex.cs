using System.Security.Cryptography;
using System.Text;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Roles.Core.Indexes;

/// <summary>
/// The roles allowed to read each published item of a content type whose <c>RolePickerPart</c> restricts it (the
/// Content Access Control feature keeps it): one row per picked role. An item with no role picked is open to everyone,
/// so it gets two rows, <c>Anonymous</c> and <c>Authenticated</c>, and a reader's roles from
/// <see cref="ContentAccessRoles.GetReaderRoles"/> always meet it. Items of types that are not restricted and drafts
/// get no row.
/// </summary>
/// <remarks>
/// A list or a search of a restricted type keeps to what its reader may open in SQL rather than authorizing each item:
/// <c>index.ContentItemId.IsIn&lt;ContentAccessRoleIndex&gt;(row =&gt; row.ContentItemId, row =&gt; row.RoleName.IsIn(roles))</c>
/// against an index of published items, with the reader's roles from
/// <see cref="ContentAccessRoles.GetIndexedReaderRoles"/>, skipped for a reader who
/// <see cref="ContentAccessRoles.SeesEverything"/>. A role name is kept in the form <see cref="ToIndexedRoleName"/>
/// gives, so a name longer than the column still gets its row and is matched.
/// </remarks>
public sealed class ContentAccessRoleIndex : MapIndex
{
    /// <summary>
    /// The longest value of <see cref="RoleName"/>, the column's length.
    /// </summary>
    public const int MaxRoleNameLength = 255;

    // The hex characters of the hash that ends the indexed form of a long role name.
    private const int HashLength = 32;

    /// <summary>
    /// The form a role name is kept in <see cref="RoleName"/>: the name itself when it fits the column; otherwise its
    /// first characters, a <c>~</c> and a hash of the whole name (ignoring case), which still fits and still tells long
    /// names apart. Apply it to the reader's roles too when querying the index.
    /// </summary>
    /// <param name="roleName">The role name.</param>
    /// <returns>The indexed form.</returns>
    public static string ToIndexedRoleName(string roleName)
    {
        if (roleName is null || roleName.Length <= MaxRoleNameLength)
        {
            return roleName;
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(roleName.ToUpperInvariant())))[..HashLength];

        // Cut between characters, never inside a surrogate pair, so the value stays valid text for every database.
        var length = MaxRoleNameLength - HashLength - 1;

        if (char.IsHighSurrogate(roleName[length - 1]))
        {
            length--;
        }

        return string.Concat(roleName.AsSpan(0, length), "~", hash);
    }

    /// <summary>
    /// Gets or sets the item.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the item's content type.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets a role allowed to read the item.
    /// </summary>
    public string RoleName { get; set; }
}
