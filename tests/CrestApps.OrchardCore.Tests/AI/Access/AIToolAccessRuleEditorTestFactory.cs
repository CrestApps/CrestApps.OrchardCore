using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Builds the "Who may use it" editor service for the tests of the editors of tools configured as data, with the
/// permissions of a test site and an editor who holds one of them (or all, with <c>*</c>).
/// </summary>
internal static class AIToolAccessRuleEditorTestFactory
{
    public static readonly Permission ManageOrders = new("ManageTestOrders", LocalizationSource.Create("Manage orders"));

    public static readonly Permission ManageRefunds = new("ManageTestRefunds", LocalizationSource.Create("Manage refunds"));

    /// <summary>
    /// A permission the Anonymous role of the test site holds, as Orchard Core's View content is by default.
    /// </summary>
    public static readonly Permission ViewPages = new("ViewTestPages", LocalizationSource.Create("View pages"));

    public static AIToolAccessRuleEditor Create(string held = null)
        => CreateHolding(held is null ? [] : [held]);

    public static AIToolAccessRuleEditor CreateHolding(params string[] held)
    {
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(service => service.GetPermissionsAsync()).ReturnsAsync([ManageOrders, ManageRefunds, ViewPages]);
        permissionService.Setup(service => service.FindByNameAsync(ManageOrders.Name)).ReturnsAsync(ManageOrders);
        permissionService.Setup(service => service.FindByNameAsync(ManageRefunds.Name)).ReturnsAsync(ManageRefunds);
        permissionService.Setup(service => service.FindByNameAsync(ViewPages.Name)).ReturnsAsync(ViewPages);

        var roleService = new Mock<IRoleService>();
        roleService
            .Setup(service => service.GetRoleClaimsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string role, CancellationToken _) => role == "Anonymous" ? [new Claim(Permission.ClaimType, ViewPages.Name)] : []);

        var services = new ServiceCollection()
            .AddSingleton(roleService.Object)
            .AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>()
            .BuildServiceProvider();

        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().Any(requirement => held.Contains("*") || held.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("test")) },
        };

        return new AIToolAccessRuleEditor(
            permissionService.Object,
            authorizationService.Object,
            httpContextAccessor,
            services,
            new PassThroughStringLocalizer<AIToolAccessRuleEditor>());
    }
}
