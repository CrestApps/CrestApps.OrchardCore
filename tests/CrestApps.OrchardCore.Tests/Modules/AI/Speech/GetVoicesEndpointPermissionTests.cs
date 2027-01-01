using System.Security.Claims;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Speech;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Speech;

/// <summary>
/// The text-to-speech voice list is shown on the AI settings page and in the persona editor, so whoever may manage AI
/// profiles or personas gets it, and nobody else.
/// </summary>
public sealed class GetVoicesEndpointPermissionTests
{
    [Theory]
    [InlineData(nameof(AIPermissions.ManageAIProfiles), StatusCodes.Status200OK)]
    [InlineData(nameof(AIPermissions.ManageAIPersonas), StatusCodes.Status200OK)]
    [InlineData(nameof(AIPermissions.ManageAIProfileTemplates), StatusCodes.Status403Forbidden)]
    [InlineData(nameof(AIPermissions.QueryAnyAIProfile), StatusCodes.Status403Forbidden)]
    [InlineData(null, StatusCodes.Status403Forbidden)]
    public async Task TheVoiceList_IsForThePagesThatShowIt(string permission, int expected)
    {
        // Arrange
        var authentication = new Mock<IAuthenticationService>();
        authentication
            .Setup(service => service.ForbidAsync(It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<AuthenticationProperties>()))
            .Callback((HttpContext context, string _, AuthenticationProperties _) => context.Response.StatusCode = StatusCodes.Status403Forbidden)
            .Returns(Task.CompletedTask);

        var accessor = new HttpContextAccessor();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddRouting()
            .AddSingleton(Authorization(permission))
            .AddSingleton(authentication.Object)
            .AddSingleton<IHttpContextAccessor>(accessor)
            .AddSingleton(Mock.Of<IAIDeploymentManager>())
            .AddSingleton(Mock.Of<ISpeechVoiceResolver>())
            .AddSingleton(Mock.Of<ILocalizationService>())
            .BuildServiceProvider();
        var routes = new TestRouteBuilder(services);
        routes.AddGetVoicesEndpoint();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Test")),
        };
        httpContext.Request.Method = HttpMethods.Get;
        httpContext.Response.Body = new MemoryStream();
        accessor.HttpContext = httpContext;

        // Act
        await Assert.Single(routes.DataSources.SelectMany(source => source.Endpoints)).RequestDelegate(httpContext);

        // Assert
        Assert.Equal(expected, httpContext.Response.StatusCode);
    }

    private static IAuthorizationService Authorization(string granted)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                granted is not null && requirements.OfType<PermissionRequirement>().Any(requirement => requirement.Permission.Name == granted)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return authorization.Object;
    }

    private sealed class TestRouteBuilder : IEndpointRouteBuilder
    {
        public TestRouteBuilder(IServiceProvider services)
            => ServiceProvider = services;

        public IServiceProvider ServiceProvider { get; }

        public ICollection<EndpointDataSource> DataSources { get; } = [];

        public IApplicationBuilder CreateApplicationBuilder()
            => new ApplicationBuilder(ServiceProvider);
    }
}
