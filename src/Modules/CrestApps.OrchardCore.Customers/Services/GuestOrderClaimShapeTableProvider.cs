using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// Offers the guest-order claim link where the customer sees their orders: the storefront account's orders page (the
/// Orders module's <c>AccountOrders</c> shape) gets the <c>GuestOrderClaimWrapper</c> wrapper, which shows the offer above
/// the orders, for a signed-in user whose address isn't proved. Every such user sees it, worded conditionally, so the
/// page never tells whether guest orders were placed with the address.
/// </summary>
internal sealed class GuestOrderClaimShapeTableProvider : IShapeTableProvider
{
    internal const string WrapperShapeType = "GuestOrderClaimWrapper";

    internal const string EmailProperty = "GuestOrderClaimEmail";

    private readonly IHttpContextAccessor _httpContextAccessor;

    public GuestOrderClaimShapeTableProvider(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public ValueTask DiscoverAsync(ShapeTableBuilder builder)
    {
        builder.Describe("AccountOrders")
            .OnDisplaying(async displaying =>
            {
                if (_httpContextAccessor.HttpContext is not { } httpContext ||
                    httpContext.User.Identity?.IsAuthenticated != true ||
                    displaying.Shape.Metadata.Wrappers.Contains(WrapperShapeType))
                {
                    return;
                }

                var userManager = httpContext.RequestServices.GetRequiredService<UserManager<IUser>>();

                if (await userManager.GetUserAsync(httpContext.User) is User account && GuestOrderClaims.CanRequest(account))
                {
                    displaying.Shape.Properties[EmailProperty] = account.Email;
                    displaying.Shape.Metadata.Wrappers.Add(WrapperShapeType);
                }
            });

        return ValueTask.CompletedTask;
    }
}
