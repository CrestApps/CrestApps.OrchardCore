using System.Security.Claims;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Memberships.Handlers;

/// <summary>
/// Makes or extends a membership when its order is paid, from the product version it bought, and ends it when the order
/// is canceled or refunded in full.
/// </summary>
internal sealed class MembershipOrderEventHandler : OrderLineGrantHandlerBase<MembershipPart>
{
    private readonly MembershipService _memberships;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly SignInManager<IUser> _signInManager;
    private readonly IUserService _userService;

    internal readonly IStringLocalizer S;

    public MembershipOrderEventHandler(
        MembershipService memberships,
        IContentManager contentManager,
        IHttpContextAccessor httpContextAccessor,
        SignInManager<IUser> signInManager,
        IUserService userService,
        IStringLocalizer<MembershipOrderEventHandler> stringLocalizer)
        : base(contentManager)
    {
        _memberships = memberships;
        _httpContextAccessor = httpContextAccessor;
        _signInManager = signInManager;
        _userService = userService;
        S = stringLocalizer;
    }

    // A guest's order makes no membership, since there's no account to put in a role.
    protected override Task<bool> CanGrantAsync(Order order, CancellationToken cancellationToken)
        => Task.FromResult(!string.IsNullOrEmpty(order.UserId));

    protected override Task<ISet<string>> GetGrantedLineIdsAsync(Order order, CancellationToken cancellationToken)
        => _memberships.GetGrantedLineIdsAsync(order, cancellationToken);

    protected override Task<bool> GrantLineAsync(OrderLineGrantContext<MembershipPart> context, CancellationToken cancellationToken)
        => _memberships.GrantLineAsync(context.Order, context.Line, context.Part, cancellationToken);

    protected override Task RevokeLineAsync(Order order, OrderLine line, OrderRevokeReason reason, CancellationToken cancellationToken)
        => _memberships.RevokeLineAsync(
            order,
            line,
            reason == OrderRevokeReason.Canceled
                ? S["Its order was canceled."]
                : S["Its order was refunded."],
            cancellationToken);

    protected override async Task GrantedAsync(Order order, int granted, CancellationToken cancellationToken)
    {
        if (granted == 0)
        {
            return;
        }

        // Roles are read from the sign-in, so a buyer paying now is signed in again to open what they bought at once.
        // Paid any other way, such as by a payment provider's webhook, the sign-in catches up when it's next checked.
        // A refresh writes the account's current security stamp but keeps the cookie's other claims, such as the provider
        // it signed in through, so a cookie older than the account's last credential change is left to that check, which
        // signs it out: refreshed, it would show a login it never used to "Confirm it's you".
        if (_httpContextAccessor.HttpContext?.User is { } principal &&
            principal.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId &&
            userId == order.UserId &&
            await _userService.GetUserByUniqueIdAsync(userId) is { } user &&
            await _signInManager.ValidateSecurityStampAsync(principal) is not null)
        {
            await _signInManager.RefreshSignInAsync(user);
        }
    }
}

/// <summary>
/// A membership is bought signed in: it puts an account in roles, and a guest has none. One whose roles a purchase may not
/// grant would give its buyer nothing, so it isn't sold.
/// </summary>
internal sealed class MembershipCartLineHandler : ICartLineHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly MembershipService _memberships;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public MembershipCartLineHandler(
        IHttpContextAccessor httpContextAccessor,
        MembershipService memberships,
        IStringLocalizer<MembershipCartLineHandler> stringLocalizer,
        ILogger<MembershipCartLineHandler> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _memberships = memberships;
        S = stringLocalizer;
        _logger = logger;
    }

    public async Task PrepareAsync(CartLinePrepareContext context, CancellationToken cancellationToken = default)
    {
        if (await GetProblemAsync(context.ContentItem, context.Title) is { } problem)
        {
            context.Refuse(problem);
        }
    }

    public async Task EvaluateAsync(CartLineEvaluateContext context, CancellationToken cancellationToken = default)
        => context.Problem ??= await GetProblemAsync(context.ContentItem, context.Title);

    private async Task<LocalizedString> GetProblemAsync(ContentItem contentItem, string title)
    {
        if (contentItem?.TryGet<MembershipPart>(out var part) != true)
        {
            return null;
        }

        if (!IsSignedIn())
        {
            return S["Sign in to buy {0}: a membership is for your account.", title];
        }

        if (!await _memberships.GivesNothingAsync(part))
        {
            return null;
        }

        _logger.LogWarning("The membership '{ContentItemId}' can't be bought: a purchase may grant none of the roles it names, so its buyer would get nothing. Choose other roles on the product, or allow them in the membership settings.", contentItem.ContentItemId);

        return S["{0} can't be bought right now.", title];
    }

    private bool IsSignedIn()
        => _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true;
}
