using System.Security.Claims;
using CrestApps.OrchardCore.Bookings.Controllers;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// #1801: a buyer whose request to book was over the limit read a JSON text in place of the form, and what they typed was
/// gone.
/// </summary>
public sealed class BookingRequestLimitTests
{
    [Fact]
    public async Task RequestBooking_OverTheLimit_ShowsTheFormWithTheMessage_AndSendsNothing()
    {
        // Arrange
        var requests = new Mock<IOrderRequestService>(MockBehavior.Strict);
        var controller = new BookingsController(new ModelShapeFactory(), new RecordingNotifier(), new EchoHtmlLocalizer<BookingsController>(), RecipeRoundTrip.Localizer<BookingsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = RefusedAttempts.CreateRequest() },
            TempData = Mock.Of<ITempDataDictionary>(),
        };
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "ana")], "Test"));

        // Act
        var result = await controller.RequestBookingPost(new BookingRequestViewModel { Message = "A cot, please." }, requests.Object, RefusedAttempts.CreateLimiter());

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        var form = Assert.IsAssignableFrom<BookingRequestViewModel>(view.Model);

        RefusedAttempts.AssertRefused(controller.HttpContext);
        Assert.Equal("Request", view.ViewName);
        Assert.Equal("A cot, please.", form.Message);
        Assert.Contains("Try again in 30 minutes.", Assert.Single(form.Problems), StringComparison.Ordinal);
    }
}
