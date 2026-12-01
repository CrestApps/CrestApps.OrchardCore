using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using OrchardCore.ContentManagement.Records;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// A content access filter whose role index hides the hits a predicate picks, and filters no query.
/// </summary>
internal sealed class HiddenHitsFilter : IContentAccessQueryFilter
{
    private readonly Func<string, bool> _hidden;

    public HiddenHitsFilter(Func<string, bool> hidden)
    {
        _hidden = hidden;
    }

    public ClaimsPrincipal GetReader()
        => new(new ClaimsIdentity());

    public Task<Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => Task.FromResult<Expression<Func<ContentItemIndex, bool>>>(null);

    public Task<IReadOnlySet<string>> GetHiddenAsync(IReadOnlyCollection<string> contentItemIds, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlySet<string>>(contentItemIds.Where(_hidden).ToHashSet(StringComparer.Ordinal));
}
