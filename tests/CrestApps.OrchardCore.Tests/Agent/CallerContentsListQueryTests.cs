using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Agent;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents.Services;
using OrchardCore.Contents.ViewModels;
using OrchardCore.DisplayManagement.ModelBinding;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The tools list content items with the query service of the admin Content Items page, which reads the user of the
/// request. A tool that runs for someone else lists for that caller: their content types and their own items.
/// </summary>
public sealed class CallerContentsListQueryTests
{
    [Fact]
    public void TheUserOfTheRequest_GetsTheRegisteredService()
    {
        // Arrange
        using var provider = CreateServices();
        using var scope = provider.CreateScope();

        // Act
        var query = CallerContentsListQuery.GetQueryService(scope.ServiceProvider);

        // Assert
        Assert.Same(scope.ServiceProvider.GetRequiredService<IContentsAdminListQueryService>(), query);
        Assert.Equal(AgentToolTestContext.UserId, Assert.IsType<RequestUserQueryService>(query).UserId);
    }

    [Fact]
    public void AnotherCaller_IsTheUserTheListIsFor_AndTheRequestKeepsItsOwn()
    {
        // Arrange: a staff member's request starts the turn, and the tool runs for somebody else.
        using var provider = CreateServices();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<IUserAccessor>().User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "other-1")], "Test"));

        // Act
        var query = Assert.IsType<RequestUserQueryService>(CallerContentsListQuery.GetQueryService(services));

        // Assert
        Assert.Equal("other-1", query.UserId);
        Assert.Equal("other-1", query.FilterUserId);
        Assert.Equal(AgentToolTestContext.UserId, services.GetRequiredService<IHttpContextAccessor>().HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    [Fact]
    public void AVisitor_OwnsNothing_AndNeverListsForTheStaffMemberOfTheRequest()
    {
        // Arrange
        using var provider = CreateServices();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<IUserAccessor>().User = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var query = Assert.IsType<RequestUserQueryService>(CallerContentsListQuery.GetQueryService(services));

        // Assert: an empty ID would match the items without an owner.
        Assert.NotEqual(AgentToolTestContext.UserId, query.UserId);
        Assert.NotEqual(AgentToolTestContext.UserId, query.FilterUserId);
        Assert.False(string.IsNullOrEmpty(query.UserId));
        Assert.False(query.User.Identity.IsAuthenticated);
    }

    private static ServiceProvider CreateServices()
    {
        var services = AgentToolTestContext.CreateServices();

        services.AddScoped<RequestUserFilter>();
        services.AddScoped<IContentsAdminListQueryService, RequestUserQueryService>();
        services.AddSingleton(new CallerContentsListQuery(services));

        return services.BuildServiceProvider();
    }

    // A service of the list that reads the request itself.
    private sealed class RequestUserFilter
    {
        public RequestUserFilter(IHttpContextAccessor httpContextAccessor)
        {
            UserId = httpContextAccessor.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        public string UserId { get; }
    }

    // As Orchard Core's service, it hands its service provider to the filters, which read the user of the request.
    private sealed class RequestUserQueryService : IContentsAdminListQueryService
    {
        private readonly IServiceProvider _services;

        public RequestUserQueryService(IServiceProvider services)
        {
            _services = services;
        }

        public ClaimsPrincipal User => _services.GetRequiredService<IHttpContextAccessor>().HttpContext.User;

        public string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        public string FilterUserId => _services.GetRequiredService<RequestUserFilter>().UserId;

        public Task<IQuery<ContentItem>> QueryAsync(ContentOptionsViewModel model, IUpdateModel updater)
            => throw new NotSupportedException();
    }
}
