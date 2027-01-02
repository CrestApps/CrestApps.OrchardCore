using System.Security.Claims;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Asks every registered <see cref="IContentListRestriction"/> at once.
/// </summary>
public static class ContentListRestrictionExtensions
{
    /// <summary>
    /// The ids of every published item of some content types that one of the restrictions keeps from the reader. It throws
    /// when one of them can't say, so nothing is listed without it.
    /// </summary>
    /// <param name="restrictions">The features that restrict single content items.</param>
    /// <param name="contentTypes">The names of the content types that are listed, or none when every type is.</param>
    /// <param name="reader">The reader, or <see langword="null"/> for a visitor.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The content item ids, always in the same order, so readers with the same rights share a cached search.</returns>
    public static async Task<string[]> GetHiddenIdsAsync(
        this IEnumerable<IContentListRestriction> restrictions,
        IReadOnlyCollection<string> contentTypes,
        ClaimsPrincipal reader,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(restrictions);

        var hidden = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var restriction in restrictions)
        {
            hidden.UnionWith(await restriction.GetHiddenIdsAsync(contentTypes, reader, cancellationToken));
        }

        return [.. hidden];
    }
}
