using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement.Records;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// A content access filter whose role index hides the hits a predicate picks, and filters no query.
/// </summary>
internal sealed class HiddenHitsFilter : IContentAccessQueryFilter
{
    private readonly Func<string, bool> _hidden;
    private readonly IHttpContextAccessor _accessor;

    public HiddenHitsFilter(Func<string, bool> hidden, IHttpContextAccessor accessor = null)
    {
        _hidden = hidden;
        _accessor = accessor;
    }

    public ClaimsPrincipal GetReader()
        => _accessor?.HttpContext?.User ?? new(new ClaimsIdentity());

    public Task<Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => Task.FromResult<Expression<Func<ContentItemIndex, bool>>>(null);

    public Task<IReadOnlySet<string>> GetHiddenAsync(IReadOnlyCollection<string> contentItemIds, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlySet<string>>(reader?.IsInRole("Member") == true ? new HashSet<string>() : contentItemIds.Where(_hidden).ToHashSet(StringComparer.Ordinal));

    public Task<IReadOnlyCollection<string>> GetHiddenIdsAsync(IReadOnlyCollection<string> contentTypes, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<string>>([]);
}
