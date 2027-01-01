using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Controllers;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Users;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// The limit on joining a waitlist (#1798). Behind a proxy whose forwarded address no one applied, every guest has the
/// proxy's address: counted by it, sixty places an hour were all the waitlists took. A signed-in customer counts by their
/// account, wherever they come from, so what guests do never keeps them out.
/// </summary>
public sealed class BookingWaitlistSharedNetworkTests
{
    private readonly IAttemptLimiter _limiter = CreateLimiter(new CrestApps.OrchardCore.Bookings.Startup());

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task GuestsBehindAProxyNoOneApplied_AreRefused_OnceTogetherTheyAskedThreeHundredTimes(string proxy)
    {
        // Act
        var statuses = await JoinAsync(301, proxy);
        var otherAddress = await JoinAsync(1, OtherPrivateAddress);
        var signedIn = await JoinAsync(1, proxy, _ => "ana");

        // Assert
        Assert.All(statuses.Take(300), status => Assert.Equal(StatusCodes.Status200OK, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);
        Assert.Equal([StatusCodes.Status200OK], otherAddress);
        Assert.Equal([StatusCodes.Status200OK], signedIn);
    }

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(PublicAddress)]
    public async Task ASignedInCustomer_IsHeldToSixty_ByTheirAccount(string address)
    {
        // Act
        var own = await JoinAsync(61, address, _ => "ana");
        var otherCustomer = await JoinAsync(1, address, _ => "ben");
        var guest = await JoinAsync(1, address);

        // Assert
        Assert.All(own.Take(60), status => Assert.Equal(StatusCodes.Status200OK, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, own[^1]);
        Assert.Equal([StatusCodes.Status200OK], otherCustomer);
        Assert.Equal([StatusCodes.Status200OK], guest);
    }

    [Fact]
    public async Task AGuestWithAnAddressOfTheirOwn_IsHeldToSixty()
    {
        // Act
        var statuses = await JoinAsync(61, PublicAddress);

        // Assert
        Assert.All(statuses.Take(60), status => Assert.Equal(StatusCodes.Status200OK, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);
    }

    // Asks for a place on the waitlist of a product that isn't there, which is counted as any other.
    private async Task<List<int>> JoinAsync(int count, string address, Func<int, string> getUserName = null)
    {
        var statuses = new List<int>();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        for (var i = 0; i < count; i++)
        {
            var httpContext = Create(address, getUserName?.Invoke(i));
            httpContext.Request.Headers.Accept = "application/json";

            var controller = new BookingWaitlistController(null, Mock.Of<IContentManager>(), Mock.Of<INotifier>(), RecipeRoundTrip.Localizer<BookingWaitlistController>(), new EchoHtmlLocalizer<BookingWaitlistController>())
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
            };

            await controller.Join("camp", "2026-07-06", 1, "Ann", $"ann{i}@example.com", null, null, users.Object, null, _limiter);
            statuses.Add(httpContext.Response.StatusCode);
        }

        return statuses;
    }
}
