using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ITestPaymentAccess"/>: the signed-in person, or the API client, of the current request needs the
/// <see cref="CheckoutPermissions.UseTestPaymentProviders"/> permission.
/// </summary>
public sealed class TestPaymentAccess : ITestPaymentAccess
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestPaymentAccess"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The accessor of the current request.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public TestPaymentAccess(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    /// <inheritdoc/>
    public async Task<bool> IsAllowedAsync(CancellationToken cancellationToken = default)
        => _httpContextAccessor.HttpContext?.User is { } user &&
            await _authorizationService.AuthorizeAsync(user, CheckoutPermissions.UseTestPaymentProviders);
}
