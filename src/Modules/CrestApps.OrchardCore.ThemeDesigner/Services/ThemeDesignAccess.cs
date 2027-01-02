using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What the signed-in user may change. Every kind of item names the permissions it needs, those of the module that owns
/// what it changes, so nobody can publish what they couldn't change by hand.
/// </summary>
internal sealed class ThemeDesignAccess
{
    /// <summary>
    /// Lets someone change items whose feature is off, which nothing checks. No role can be given it, so only people who
    /// may do everything on the site have it. Without it, a feature that never comes back would block a profile for good.
    /// </summary>
    internal static readonly Permission ChangeItemsOfMissingFeatures = new("ChangeAppearanceItemsOfMissingFeatures", LocalizationSource.Create<ThemeDesignAccess>("Change appearance items of features that are off"), isSecurityCritical: true);

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ThemeProfileItemOptions _options;

    internal readonly IStringLocalizer S;

    public ThemeDesignAccess(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IOptions<ThemeProfileItemOptions> options,
        IStringLocalizer<ThemeDesignAccess> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _options = options.Value;
        S = stringLocalizer;
    }

    private ClaimsPrincipal User
        => _httpContextAccessor.HttpContext?.User;

    /// <summary>
    /// Gets the id of the signed-in user.
    /// </summary>
    public string UserId
        => User?.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Gets the name of the signed-in user.
    /// </summary>
    public string UserName
        => User?.Identity?.Name;

    /// <summary>
    /// Gets a kind, or <see langword="null"/> when the feature that brings it is off.
    /// </summary>
    /// <param name="kind">The name of the kind.</param>
    public ThemeProfileItemSource GetSource(string kind)
        => string.IsNullOrEmpty(kind) ? null : _options.Sources.GetValueOrDefault(kind);

    /// <summary>
    /// Lists the kinds the user may change, in the order they are offered.
    /// </summary>
    public async Task<IReadOnlyList<ThemeProfileItemSource>> ListSourcesAsync()
    {
        var sources = new List<ThemeProfileItemSource>();

        foreach (var source in _options.Sources.Values.OrderBy(source => source.Order).ThenBy(source => source.DisplayName?.Value))
        {
            if (await CanManageAsync(source.Name))
            {
                sources.Add(source);
            }
        }

        return sources;
    }

    /// <summary>
    /// Gets whether the user may change items of a kind.
    /// </summary>
    /// <param name="kind">The kind of item.</param>
    public async Task<bool> CanManageAsync(string kind)
    {
        if (GetSource(kind) is not { } source || User is not { } user || string.IsNullOrEmpty(UserId))
        {
            return false;
        }

        foreach (var permission in source.Permissions)
        {
            if (!await _authorizationService.AuthorizeAsync(user, permission))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gets whether the user may change items of any kind.
    /// </summary>
    public async Task<bool> CanDesignAsync()
    {
        foreach (var kind in _options.Sources.Keys)
        {
            if (await CanManageAsync(kind))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets why the user can't change how the site looks at all, or <see langword="null"/> when they can.
    /// </summary>
    public async Task<string> GetRefusalAsync()
        => string.IsNullOrEmpty(UserId)
            ? S["Sign in to change how the site looks."]
            : await CanDesignAsync() ? null : S["You aren't allowed to change how the site looks."];

    /// <summary>
    /// Gets why the user can't change items of a kind now, or <see langword="null"/> when they can.
    /// </summary>
    /// <param name="kind">The kind of item.</param>
    public async Task<string> GetRefusalAsync(string kind)
    {
        if (string.IsNullOrEmpty(UserId))
        {
            return S["Sign in to change how the site looks."];
        }

        if (GetSource(kind) is not { } source)
        {
            return S["The feature that brings items of the type '{0}' is off. Turn it on to change them.", kind];
        }

        return await CanManageAsync(kind)
            ? null
            : S["You aren't allowed to change this type of item: {0}.", source.DisplayName.Value];
    }

    /// <summary>
    /// Gets whether the user may take out and publish items whose feature is off.
    /// </summary>
    public async Task<bool> CanChangeItemsOfMissingFeaturesAsync()
        => User is { } user && !string.IsNullOrEmpty(UserId) && await _authorizationService.AuthorizeAsync(user, ChangeItemsOfMissingFeatures);

    /// <summary>
    /// Gets why the user can't change items of some kinds. The rules of a kind come with its feature, so while that is off
    /// only someone who may do everything can change such items.
    /// </summary>
    /// <param name="kinds">The kinds.</param>
    public async Task<IReadOnlyList<string>> GetRefusalsAsync(IEnumerable<string> kinds)
    {
        var refusals = new List<string>();

        foreach (var kind in kinds.Distinct(StringComparer.Ordinal))
        {
            if (GetSource(kind) is null && await CanChangeItemsOfMissingFeaturesAsync())
            {
                continue;
            }

            if (await GetRefusalAsync(kind) is { } refusal)
            {
                refusals.Add(refusal);
            }
        }

        return refusals;
    }
}
