using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Core.Handlers;

/// <summary>
/// The base of a content handler that holds a part's value to the people who may choose it, whatever saves the item: the
/// editor, the content API, an import, a restore or an AI tool. It tells the value an item is saved with from the one it
/// was stored with, so a save that leaves the value alone needs no extra right.
/// </summary>
/// <remarks>
/// <para>
/// It handles the whole item, not the part. Orchard Core runs part handlers in the order of the type's parts: one part
/// whose data can't be read ends that loop and the item still counts as valid, and a part the type doesn't have is never
/// visited, though whatever reads it from the item finds it. Register it with
/// <see cref="ProtectedPartServiceCollectionExtensions.AddProtectedPartHandler{THandler}"/>.
/// </para>
/// <para>
/// The content manager is built with every content handler, so a handler can't take a service that needs the content
/// manager. Many authorization handlers do, so take the <see cref="Lazy{T}"/> of <c>IAuthorizationService</c>.
/// </para>
/// <para>
/// A save with no signed-in user (setup, a background task, a remote deployment) is trusted, as its content comes from
/// whoever configured it. A chat that goes on without its request still has its caller
/// (<see cref="ToolCallerIdentity"/>).
/// </para>
/// </remarks>
/// <typeparam name="TPart">The part that holds the value.</typeparam>
/// <typeparam name="TValue">The value. It must be a copy: the part it came from is changed by the save.</typeparam>
public abstract class ProtectedPartHandlerBase<TPart, TValue> : ContentHandlerBase
    where TPart : ContentPart
    where TValue : class
{
    // What the latest stored version of each item held, before anything in this scope changed it.
    private readonly Dictionary<string, TValue> _stored = new(StringComparer.Ordinal);

    private readonly ISession _session;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IEnumerable<IUserAccessor> _userAccessors;
    private readonly ILogger _logger;

    protected readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProtectedPartHandlerBase{TPart, TValue}"/> class.
    /// </summary>
    /// <param name="session">The session the content manager uses.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the signed-in user saving the item.</param>
    /// <param name="userAccessors">The user accessors, for the caller of a chat that runs without a request.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ProtectedPartHandlerBase(
        ISession session,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IUserAccessor> userAccessors,
        ILogger logger,
        IStringLocalizer stringLocalizer)
    {
        _session = session;
        _httpContextAccessor = httpContextAccessor;
        _userAccessors = userAccessors;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public sealed override Task LoadedAsync(LoadContentContext context)
    {
        // Only a stored document has an id: a snapshot of the audit trail says it is the latest version too, as it was when
        // it was taken. The first load wins, since a later one may hand out what this scope changed.
        if (context.ContentItem is { Latest: true, Id: > 0, ContentItemId.Length: > 0 } item && !_stored.ContainsKey(item.ContentItemId))
        {
            _stored[item.ContentItemId] = ReadStored(item);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public sealed override async Task ValidatingAsync(ValidateContentContext context)
    {
        if (GetSignedInUser() is not { } user)
        {
            return;
        }

        try
        {
            await ValidateAsync(context, user);
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            // The content manager logs an exception of a handler and goes on, so without this the save would pass.
            _logger.LogWarning(ex, "The {PartName} of a content item could not be checked, so the item is not valid.", typeof(TPart).Name);

            context.Fail(S["The {0} of this item can't be checked, so the item wasn't saved. Check that its data is complete and correct.", typeof(TPart).Name], typeof(TPart).Name);
        }
    }

    /// <summary>
    /// Fails the validation when <paramref name="user"/> may not save the item with the value it has. An exception fails it
    /// too.
    /// </summary>
    /// <param name="context">The validation.</param>
    /// <param name="user">The signed-in user saving the item.</param>
    protected abstract Task ValidateAsync(ValidateContentContext context, ClaimsPrincipal user);

    /// <summary>
    /// Copies the value out of the part.
    /// </summary>
    /// <param name="part">The part.</param>
    protected abstract TValue GetValue(TPart part);

    /// <summary>
    /// Returns the value the item is saved with, or <see langword="null"/> when the item doesn't have the part. It is read
    /// whether or not the item's type has the part, as what uses the value reads it.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    protected TValue GetValue(ContentItem contentItem)
        => contentItem.TryGet<TPart>(out var part) ? GetValue(part) : null;

    /// <summary>
    /// Returns the value the latest stored version of the item held before this save, or <see langword="null"/> when there
    /// is none.
    /// </summary>
    /// <param name="contentItem">The content item being saved.</param>
    protected async Task<TValue> GetStoredValueAsync(ContentItem contentItem)
    {
        var contentItemId = contentItem.ContentItemId;

        if (string.IsNullOrEmpty(contentItemId))
        {
            return null;
        }

        if (_stored.TryGetValue(contentItemId, out var stored))
        {
            return stored;
        }

        // The item is the latest version and was never loaded: it is new, so nothing was stored before it.
        if (contentItem is { Latest: true, Id: > 0 })
        {
            return null;
        }

        // A restore or an import brings the item from elsewhere, so what it replaces may not have been loaded. The restored
        // version may be stored already, and a deleted item has no latest version: then the last one it had counts.
        var versions = await _session.Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == contentItemId)
            .OrderByDescending(index => index.Latest)
            .ThenByDescending(index => index.ModifiedUtc)
            .ThenByDescending(index => index.Id)
            .Take(2)
            .ListAsync();
        var replaced = versions.FirstOrDefault(version => !ReferenceEquals(version, contentItem));

        return _stored[contentItemId] = replaced is null ? null : ReadStored(replaced);
    }

    /// <summary>
    /// Returns the signed-in user the save is made for, or <see langword="null"/> when the site makes it itself.
    /// </summary>
    protected ClaimsPrincipal GetSignedInUser()
        => ToolCallerIdentity.GetCaller(_userAccessors, _httpContextAccessor) is { Identity.IsAuthenticated: true } user ? user : null;

    // Stored data that can't be read counts as none, so whoever saves the item needs the right to choose the value.
    private TValue ReadStored(ContentItem contentItem)
    {
        try
        {
            return GetValue(contentItem);
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(ex, "The stored {PartName} of a content item can't be read.", typeof(TPart).Name);
            }

            return null;
        }
    }
}
