using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents.Services;
using OrchardCore.Contents.ViewModels;
using OrchardCore.DisplayManagement.ModelBinding;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Gives the tools the query service of the admin Content Items page for the caller of the tool. That page is always for
/// the user of the request, and its filters read them from the request: which content types they may view, and whose items
/// are "owned by me". A tool can run for someone else, such as a visitor on the phone while a staff member's request
/// starts the turn, or a service identity after a chat, and it lists only what that caller may see.
/// </summary>
/// <remarks>
/// The user of the request is not replaced, because other work of the request runs at the same time. Instead the query
/// service is built again, from its own registration, with a service provider that has the caller as the request's user.
/// </remarks>
internal sealed class CallerContentsListQuery
{
    // An ID no user has. A caller without one would otherwise own every content item that has no owner.
    private const string NobodyId = "nobody-is-signed-in";

    // The most drafts a search loads to check them, and so the most drafts a query names one by one: each is a
    // parameter, and SQL Server takes about 2,100 of them. Every version that isn't published is one, also an old version.
    private const int MaxCheckedDrafts = 1_000;

    private readonly IServiceCollection _registrations;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallerContentsListQuery"/> class.
    /// </summary>
    /// <param name="registrations">The registrations of the tenant, which are read when a tool lists content items.</param>
    public CallerContentsListQuery(IServiceCollection registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);

        _registrations = registrations;
    }

    /// <summary>
    /// Gets the query service of the admin Content Items page, for the caller of the tool.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The query service.</returns>
    public static IContentsAdminListQueryService GetQueryService(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var requestContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var caller = AIToolCallerPrincipal.Get(services);

        if (caller is not null && ReferenceEquals(caller, requestContext?.User) && HasId(caller))
        {
            return services.GetRequiredService<IContentsAdminListQueryService>();
        }

        return services.GetRequiredService<CallerContentsListQuery>().Create(services, caller);
    }

    /// <summary>
    /// Runs the query of the admin Content Items page for the caller of the tool, kept to the items the caller may open
    /// when a feature restricts single items. The restriction is part of the query, drafts included, so pages and counts
    /// stay right.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="options">The options of the list, with its parsed filter.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="keepUnchecked">Whether the query keeps the drafts it may have to hide when there are too many to check,
    /// for a caller that shows neither a count nor a page of them, and leaves them to
    /// <see cref="WithoutHiddenDraftsAsync"/>. By default the older ones are left out.</param>
    /// <returns>The query.</returns>
    public static async Task<IQuery<ContentItem>> QueryAsync(
        IServiceProvider services,
        ContentOptionsViewModel options,
        CancellationToken cancellationToken,
        bool keepUnchecked = false)
    {
        var queryService = GetQueryService(services);
        var caller = GetReader(services);
        var restrictions = new List<IContentListRestriction>();
        var readable = new List<Expression<Func<ContentItemIndex, bool>>>();

        foreach (var restriction in services.GetServices<IContentListRestriction>())
        {
            if (await restriction.GetReadablePredicateAsync(caller, cancellationToken) is { } predicate)
            {
                restrictions.Add(restriction);
                readable.Add(predicate);
            }
        }

        // A draft can be restricted further than the published version the predicates know, and its roles are not in the
        // database. So the drafts the search finds are checked first, and the hidden ones are left out by name.
        var hidden = new List<string>();
        var checkedOnly = new List<Expression<Func<ContentItemIndex, bool>>>();
        var remaining = MaxCheckedDrafts;

        foreach (var restriction in restrictions)
        {
            var contentTypes = (await restriction.GetContentTypesToCheckAsync(cancellationToken))?.ToArray();
            var drafts = (await QueryReadableAsync(queryService, options, readable)).With(DraftsOf(contentTypes));
            var count = await drafts.CountAsync(cancellationToken);

            if (count == 0 || (count > remaining && keepUnchecked))
            {
                continue;
            }

            // Nothing is left to load when another restriction used up the limit.
            var newest = remaining == 0
                ? []
                : await drafts.OrderByDescending(index => index.ModifiedUtc).Take(remaining).ListAsync(cancellationToken);
            var (visibleIds, hiddenIds) = await CheckAsync(restriction, newest, caller, cancellationToken);

            if (count > remaining)
            {
                // Too many to load for one search. The ones changed last were checked, and the older ones are left out: that
                // can hide more than it has to, and never less. GetNoteAsync tells about it.
                checkedOnly.Add(WithoutDraftsOf(contentTypes, visibleIds));
            }
            else
            {
                hidden.AddRange(hiddenIds);
            }

            remaining -= Math.Min(count, remaining);
        }

        var query = await QueryReadableAsync(queryService, options, readable.Concat(checkedOnly));

        return hidden.Count == 0
            ? query
            : query.With<ContentItemIndex>(index => index.ContentItemVersionId.IsNotIn(hidden));
    }

    /// <summary>
    /// What a tool adds to its result when <see cref="QueryAsync"/> can leave out drafts the caller may open. It depends on
    /// the caller only and not on what was found, which would tell of drafts the caller may not open.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The note, or <see langword="null"/> for a caller nothing is restricted for.</returns>
    public static async Task<string> GetNoteAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var caller = GetReader(services);

        foreach (var restriction in services.GetServices<IContentListRestriction>())
        {
            if (await restriction.GetReadablePredicateAsync(caller, cancellationToken) is not null)
            {
                return "Of the drafts and old versions of content types whose items are restricted to roles, only the 1,000 changed last are listed. Narrow the search when an older one seems to be missing.";
            }
        }

        return null;
    }

    /// <summary>
    /// Leaves out the drafts the caller may not open. <see cref="QueryAsync"/> already did, unless it was asked to keep the
    /// ones it could not check, so otherwise this only finds one that was restricted between its reads and the caller's: it
    /// is the last check before whole items are returned.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="contentItems">The items <see cref="QueryAsync"/> found.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The items the caller may open.</returns>
    public static async Task<List<ContentItem>> WithoutHiddenDraftsAsync(IServiceProvider services, IEnumerable<ContentItem> contentItems, CancellationToken cancellationToken)
    {
        var restrictions = services.GetServices<IContentListRestriction>().ToList();
        var caller = GetReader(services);
        var readable = new List<ContentItem>();

        foreach (var contentItem in contentItems)
        {
            if (contentItem.Published || await IsReadableAsync(restrictions, contentItem, caller, cancellationToken))
            {
                readable.Add(contentItem);
            }
        }

        return readable;
    }

    private static async Task<IQuery<ContentItem>> QueryReadableAsync(
        IContentsAdminListQueryService queryService,
        ContentOptionsViewModel options,
        IEnumerable<Expression<Func<ContentItemIndex, bool>>> readable)
    {
        var query = await queryService.QueryAsync(options, new NullModelUpdater());

        foreach (var predicate in readable)
        {
            query = query.With<ContentItemIndex>(predicate);
        }

        return query;
    }

    // The drafts of the types, or of every type.
    private static Expression<Func<ContentItemIndex, bool>> DraftsOf(string[] contentTypes)
        => contentTypes is null
            ? index => !index.Published
            : index => !index.Published && index.ContentType.IsIn(contentTypes);

    // Everything but the drafts of the types, or of every type, that are not among the visible ones.
    private static Expression<Func<ContentItemIndex, bool>> WithoutDraftsOf(string[] contentTypes, List<string> visibleIds)
        => contentTypes is null
            ? index => index.Published || index.ContentItemVersionId.IsIn(visibleIds)
            : index => index.Published || index.ContentType.IsNotIn(contentTypes) || index.ContentItemVersionId.IsIn(visibleIds);

    private static async Task<(List<string> Visible, List<string> Hidden)> CheckAsync(
        IContentListRestriction restriction,
        IEnumerable<ContentItem> drafts,
        ClaimsPrincipal caller,
        CancellationToken cancellationToken)
    {
        var visible = new List<string>();
        var hidden = new List<string>();

        foreach (var draft in drafts)
        {
            (await restriction.IsReadableAsync(draft, caller, cancellationToken) ? visible : hidden).Add(draft.ContentItemVersionId);
        }

        return (visible, hidden);
    }

    private static async Task<bool> IsReadableAsync(IEnumerable<IContentListRestriction> restrictions, ContentItem contentItem, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        foreach (var restriction in restrictions)
        {
            if (!await restriction.IsReadableAsync(contentItem, caller, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    private static ClaimsPrincipal GetReader(IServiceProvider services)
        => AIToolCallerPrincipal.Get(services) ?? new ClaimsPrincipal(new ClaimsIdentity());

    private IContentsAdminListQueryService Create(IServiceProvider services, ClaimsPrincipal caller)
    {
        caller ??= new ClaimsPrincipal(new ClaimsIdentity());

        if (!HasId(caller))
        {
            caller = new ClaimsPrincipal(caller.Identities.Append(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, NobodyId)])));
        }

        var registration = Find(typeof(IContentsAdminListQueryService))
            ?? throw new InvalidOperationException($"No '{nameof(IContentsAdminListQueryService)}' is registered.");

        return (IContentsAdminListQueryService)new CallerServiceProvider(this, services, caller).Create(registration);
    }

    private ServiceDescriptor Find(Type serviceType)
        => _registrations.LastOrDefault(registration => !registration.IsKeyedService && registration.ServiceType == serviceType);

    private static bool HasId(ClaimsPrincipal caller)
        => !string.IsNullOrEmpty(caller.FindFirstValue(ClaimTypes.NameIdentifier));

    /// <summary>
    /// The services of the request, except that the user of the request is the caller of the tool. A service that reads the
    /// request itself is built again, so it reads the caller too.
    /// </summary>
    private sealed class CallerServiceProvider : IServiceProvider
    {
        private readonly CallerContentsListQuery _owner;
        private readonly IServiceProvider _services;
        private readonly CallerHttpContextAccessor _httpContextAccessor;

        public CallerServiceProvider(CallerContentsListQuery owner, IServiceProvider services, ClaimsPrincipal caller)
        {
            _owner = owner;
            _services = services;
            _httpContextAccessor = new CallerHttpContextAccessor
            {
                HttpContext = new DefaultHttpContext
                {
                    User = caller,
                    RequestServices = this,
                },
            };
        }

        public object GetService(Type serviceType)
        {
            if (serviceType == typeof(IServiceProvider))
            {
                return this;
            }

            if (serviceType == typeof(IHttpContextAccessor))
            {
                return _httpContextAccessor;
            }

            return _owner.Find(serviceType) is { Lifetime: not ServiceLifetime.Singleton, ImplementationType: { IsGenericTypeDefinition: false } implementationType } registration && ReadsTheRequest(implementationType)
                ? Create(registration)
                : _services.GetService(serviceType);
        }

        public object Create(ServiceDescriptor registration)
        {
            return registration switch
            {
                { ImplementationInstance: { } instance } => instance,
                { ImplementationFactory: { } factory } => factory(this),
                _ => ActivatorUtilities.CreateInstance(this, registration.ImplementationType),
            };
        }

        private static bool ReadsTheRequest(Type implementationType)
            => implementationType.GetConstructors().Any(constructor => constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(IHttpContextAccessor)));
    }

    // Not the accessor of ASP.NET Core: that one keeps its context for the whole request, so setting it would change the
    // request itself.
    private sealed class CallerHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }
}
