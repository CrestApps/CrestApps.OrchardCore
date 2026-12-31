using CrestApps.OrchardCore.Users.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// The page that asks for the password doesn't use up what the page after it should say.
/// </summary>
public sealed class KeepNotificationsAttributeTests
{
    [Fact]
    public void TheNotificationsCookie_IsHiddenFromThePage_AndTheOthersAreKept()
    {
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Headers.Cookie = "orchauth_Default=a=b; orch_notify=saved; antiforgery=token";
        Assert.True(httpContext.Request.Cookies.ContainsKey("orch_notify"));

        new KeepNotificationsAttribute().OnResourceExecuting(new ResourceExecutingContext(new ActionContext(httpContext, new RouteData(), new ActionDescriptor()), [], []));

        Assert.Equal(["antiforgery", "orchauth_Default"], httpContext.Request.Cookies.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("a=b", httpContext.Request.Cookies["orchauth_Default"]);
        Assert.False(httpContext.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Fact]
    public void ANotificationOfThePageItself_DoesNotDeleteTheOnesKept()
    {
        var response = new DefaultHttpContext().Response;

        response.Cookies.Append("other", "1");
        response.Cookies.Delete("orch_notify");
        KeepNotificationsAttribute.KeepCookie(response.Headers);

        Assert.StartsWith("other=1", Assert.Single(response.Headers.SetCookie), StringComparison.Ordinal);
    }
}
