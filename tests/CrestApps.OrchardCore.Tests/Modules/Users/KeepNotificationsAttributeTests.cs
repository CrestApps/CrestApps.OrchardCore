using CrestApps.OrchardCore.Users.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// The page that asks for the password doesn't use up what the page after it should say.
/// </summary>
public sealed class KeepNotificationsAttributeTests
{
    [Theory]
    [InlineData(null, "orch_notify")]
    [InlineData("renamed", "renamed")]
    public void TheNotificationsCookie_IsHiddenFromThePage_AndTheOthersAreKept(string configured, string name)
    {
        using var services = new ServiceCollection().Configure<DisplayManagementCookieOptions>(options => options.Notify = configured).BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };

        httpContext.Request.Headers.Cookie = $"orchauth_Default=a=b; {name}=saved; antiforgery=token";
        Assert.True(httpContext.Request.Cookies.ContainsKey(name));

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
        KeepNotificationsAttribute.KeepCookie(response.Headers, "orch_notify");

        Assert.StartsWith("other=1", Assert.Single(response.Headers.SetCookie), StringComparison.Ordinal);
    }
}
