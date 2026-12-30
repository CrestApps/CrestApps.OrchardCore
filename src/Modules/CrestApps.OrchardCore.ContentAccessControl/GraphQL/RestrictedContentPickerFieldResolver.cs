using CrestApps.OrchardCore.ContentAccessControl.Services;
using GraphQL;
using GraphQL.Resolvers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Apis.GraphQL;
using OrchardCore.ContentFields.Fields;

namespace CrestApps.OrchardCore.ContentAccessControl.GraphQL;

/// <summary>
/// Wraps the resolvers of a content picker field's <c>contentItems</c> and <c>contentItemIds</c> GraphQL fields, which
/// load or list the picked items with no check. Before they run, the picked ids are checked against
/// <c>ContentAccessRoleIndex</c> in one query and the field is handed a copy holding only the ids the reader may open, in
/// the order picked, so the fields' paging arguments page through what the reader can see.
/// </summary>
internal sealed class RestrictedContentPickerFieldResolver : IFieldResolver
{
    /// <summary>
    /// The names of the content picker field's GraphQL fields this wraps.
    /// </summary>
    public static readonly string[] FieldNames = ["contentItems", "contentItemIds"];

    private readonly IFieldResolver _inner;

    public RestrictedContentPickerFieldResolver(IFieldResolver inner)
    {
        _inner = inner;
    }

    public async ValueTask<object> ResolveAsync(IResolveFieldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Source is not ContentPickerField { ContentItemIds: { Length: > 0 } ids } || context.RequestServices?.GetService<IContentAccessQueryFilter>() is not { } filter)
        {
            return await _inner.ResolveAsync(context);
        }

        var hidden = await GetHiddenAsync(context, filter, ids);

        if (hidden.Count == 0)
        {
            return await _inner.ResolveAsync(context);
        }

        var allowed = new ResolveFieldContext(context)
        {
            Source = new ContentPickerField { ContentItemIds = [.. ids.Where(id => !hidden.Contains(id))] },
        };

        return await _inner.ResolveAsync(allowed);
    }

    // Under the GraphQL request's lock, as Orchard Core's own resolvers read the session, since the YesSql session is not
    // shared safely between fields resolved at once.
    private static async Task<IReadOnlySet<string>> GetHiddenAsync(IResolveFieldContext context, IContentAccessQueryFilter filter, string[] ids)
    {
        var executionLock = (context.UserContext as GraphQLUserContext)?.ExecutionContextLock;

        if (executionLock is not null)
        {
            await executionLock.WaitAsync(context.CancellationToken);
        }

        try
        {
            return await filter.GetHiddenAsync(ids, filter.GetReader(), context.CancellationToken);
        }
        finally
        {
            executionLock?.Release();
        }
    }
}
