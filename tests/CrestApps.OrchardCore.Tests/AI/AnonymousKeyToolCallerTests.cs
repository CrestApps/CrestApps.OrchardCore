using System.Security.Claims;
using CrestApps.OrchardCore.Calendars.AI;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Dispatch.AI;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Learning.AI.Tools;
using CrestApps.OrchardCore.NLWeb.AI;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Scheduling.AI;
using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Staff.AI;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Transactions.AI;
using CrestApps.OrchardCore.Workforce.AI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// Review 4 (Low, left from earlier rounds): only the content tool asked <see cref="ToolCallerIdentity.IsSignedIn"/>; the
/// other building blocks' tools tested <c>Identity.IsAuthenticated</c>, so a caller signed in with a key that stands for
/// no one (a browser key, the A2A host's key) used them as one shared signed-in user, with the Authenticated role's
/// rights. Here the site gives the Authenticated role every permission, so only the sign-in check can refuse.
/// </summary>
public sealed class AnonymousKeyToolCallerTests
{
    public static TheoryData<string, string> RefusingTools => new()
    {
        { nameof(FindStaffTool), "Staff tools can only be used by a signed-in person." },
        { nameof(CreateCalendarEventTool), "The calendar can only be used by a signed-in person." },
        { nameof(MyLearningProgressTool), "This tool works only for a signed-in person." },
        { nameof(ListTicketOptionsTool), "Only a signed-in user can work with tickets." },
        { nameof(DispatchFindTechnicianTool), "Workforce tools can only be used by a signed-in person." },
        { nameof(MyPayStatementTool), "Payroll tools can only be used by a signed-in person." },
        { nameof(ConfigureSiteStructuredDataTool), "You do not have permission to manage the advanced SEO settings." },
        { nameof(ConfigureContentTypeSchemaOrgTool), "You do not have permission to edit content types." },
        { nameof(NLWebAskTool), "You may not ask this site questions." },
        { nameof(ListTimesheetsTool), WorkforceAdminToolBase.SignInRequired },
        { nameof(ListRefundsTool), TransactionsAIToolBase.NotAllowedMessage },
        { nameof(BuyShipmentLabelTool), ShippingAIToolBase.NotAllowedMessage },
    };

    [Theory]
    [MemberData(nameof(RefusingTools))]
    public async Task AToolCalledWithAnAnonymousKey_TreatsTheCallerAsNotSignedIn(string toolName, string refusal)
    {
        // Arrange
        AIFunction tool = toolName switch
        {
            nameof(FindStaffTool) => new FindStaffTool(),
            nameof(CreateCalendarEventTool) => new CreateCalendarEventTool(),
            nameof(MyLearningProgressTool) => new MyLearningProgressTool(),
            nameof(ListTicketOptionsTool) => new ListTicketOptionsTool(),
            nameof(DispatchFindTechnicianTool) => new DispatchFindTechnicianTool(),
            nameof(MyPayStatementTool) => new MyPayStatementTool(),
            nameof(ConfigureSiteStructuredDataTool) => new ConfigureSiteStructuredDataTool(),
            nameof(ConfigureContentTypeSchemaOrgTool) => new ConfigureContentTypeSchemaOrgTool(),
            nameof(NLWebAskTool) => new NLWebAskTool(),
            nameof(ListTimesheetsTool) => new ListTimesheetsTool(),
            nameof(ListRefundsTool) => new ListRefundsTool(),
            nameof(BuyShipmentLabelTool) => new BuyShipmentLabelTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName)),
        };

        using var services = CreateServices(AnonymousKeyCaller());

        // Act
        var result = await tool.InvokeAsync(new AIFunctionArguments { Services = services }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(refusal, result?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSchedulingAndInvoicingPermissionChecks_RefuseAnAnonymousKey_AndAllowAUser()
    {
        using var anonymous = CreateServices(AnonymousKeyCaller());
        using var user = CreateServices(UserCaller());

        Assert.False(await SchedulingProbe.CanManage(anonymous));
        Assert.False(await InvoicingProbe.IsAllowed(anonymous));
        Assert.True(await SchedulingProbe.CanManage(user));
        Assert.True(await InvoicingProbe.IsAllowed(user));
    }

    [Fact]
    public void TheRightsHolder_OfAnAnonymousKey_IsAVisitor_AndOfAUser_IsTheUser()
    {
        using var anonymous = CreateServices(AnonymousKeyCaller());
        using var user = CreateServices(UserCaller());

        Assert.False(ToolCallerIdentity.IsSignedIn(AnonymousKeyCaller()));
        Assert.False(ToolCallerIdentity.GetRightsHolder(anonymous).Identity.IsAuthenticated);
        Assert.Null(ToolCallerIdentity.GetSignedInCaller(anonymous));
        Assert.True(ToolCallerIdentity.GetRightsHolder(user).Identity.IsAuthenticated);
    }

    // Authenticated, with a user id, as the AI API's browser keys and the A2A host's key sign their callers in.
    private static ClaimsPrincipal AnonymousKeyCaller()
        => new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "browser-key"),
                new Claim(ToolCallerIdentity.AnonymousKeyClaimType, "true"),
            ],
            "ApiKey"));

    private static ClaimsPrincipal UserCaller()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Identity.Application"));

    // Orchard Core gives every authenticated caller the Authenticated role; here that role holds every permission.
    private static ServiceProvider CreateServices(ClaimsPrincipal caller)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object _, IEnumerable<IAuthorizationRequirement> _) =>
                user?.Identity?.IsAuthenticated == true ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var services = new ServiceCollection();
        services.AddSingleton(authorization.Object);
        // Not HttpContextAccessor, whose context is shared by every instance in the same flow.
        services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext { User = caller }));

        return services.BuildServiceProvider();
    }

    private sealed class SchedulingProbe : SchedulingAIToolBase
    {
        public static Task<bool> CanManage(IServiceProvider services)
            => CanManageAsync(services);

        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class InvoicingProbe : InvoicingToolBase
    {
        private static readonly Permission _permission = new("ProbePermission");

        public static Task<bool> IsAllowed(IServiceProvider services)
            => IsAllowedAsync(services, _permission);

        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }
}
