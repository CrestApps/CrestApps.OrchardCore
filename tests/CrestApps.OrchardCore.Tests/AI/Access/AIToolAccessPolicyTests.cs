using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The Orchard Core rules of an AI tool: a permission, a signed-in user, and a policy that checks the permission on the
/// record the call is about.
/// </summary>
public sealed class AIToolAccessPolicyTests
{
    private static readonly Permission _manageInvoices = new("ManageTestInvoices");

    [Fact]
    public void RequirePermission_AsksForTheOrchardPermission()
    {
        // Act
        var rule = Register(builder => builder.RequirePermission(_manageInvoices)).AccessRule;

        // Assert
        Assert.Same(_manageInvoices, Assert.IsType<PermissionRequirement>(rule.Requirement).Permission);
    }

    [Fact]
    public void RequireSignedInUser_AsksForASignedInUser()
    {
        // Act: CrestApps.Core's own AIToolBuilder.RequireSignedInUser() hides the extension, so call it by name.
        var rule = Register(builder => AIToolBuilderAccessExtensions.RequireSignedInUser(builder)).AccessRule;

        // Assert
        Assert.Same(SignedInUserRequirement.Instance, rule.Requirement);
    }

    [Theory]
    [InlineData(true, true, "ran")]
    [InlineData(true, false, null)]
    [InlineData(false, true, "ran")]
    [InlineData(false, false, null)]
    public async Task AToolThatNeedsAPermission_RunsForWhoeverHoldsIt_VisitorsIncluded(bool signedIn, bool holdsPermission, string expected)
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(signedIn, (permission, _) => permission == _manageInvoices && holdsPermission);
        services.AddCoreAITool<TestTool>("test_tool").RequirePermission(_manageInvoices);

        using var provider = services.BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync((AIFunction)provider.GetRequiredKeyedService<AITool>("test_tool"), provider);

        // Assert
        if (expected is null)
        {
            Assert.Contains("was not run", result, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(expected, result);
        }
    }

    [Fact]
    public async Task ARecordPolicy_HandsTheRecordItCheckedToTheTool()
    {
        // Arrange
        Invoice checkedRecord = null;
        var policy = CreatePolicy((_, resource) =>
        {
            checkedRecord = resource as Invoice;

            return true;
        });

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext("INV-1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal("INV-1", Assert.IsType<Invoice>(decision.Record).Number);
        Assert.Same(checkedRecord, decision.Record);
    }

    [Fact]
    public async Task ARecordPolicy_AnswersTheSame_ForAMissingRecordAndOneTheCallerMayNotUse()
    {
        // Arrange
        var policy = CreatePolicy((_, resource) => resource is null);

        // Act
        var notAllowed = await policy.AuthorizeAsync(CreateContext("INV-1"), TestContext.Current.CancellationToken);
        var missing = await policy.AuthorizeAsync(CreateContext("nothing"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace("INV-1", "nothing", StringComparison.Ordinal), missing.Reason);
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData("nothing", true, false)]
    public async Task ARecordPolicy_ThatWorksWithoutARecord_AllowsOnlyACallThatNamesNone(string number, bool holdsPermission, bool expected)
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => permission == _manageInvoices && resource is null && holdsPermission).BuildServiceProvider();
        var policy = new OptionalInvoicePolicy(services.GetRequiredService<IAuthorizationService>());

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext(number), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
        Assert.Null(decision.Record);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APolicy_LetsAUserPickTheTool_WithItsPermission(bool holdsPermission)
    {
        // Arrange
        var policy = CreatePolicy((permission, resource) => permission == _manageInvoices && resource is null && holdsPermission);

        // Act & Assert
        Assert.Equal(holdsPermission, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private static AIToolDefinitionEntry Register(Action<AIToolBuilder<TestTool>> declare)
    {
        return AIToolAccessTestServices.Register<TestTool>("test_tool", declare);
    }

    private static InvoicePolicy CreatePolicy(Func<Permission, object, bool> authorize)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize).BuildServiceProvider();

        return new InvoicePolicy(services.GetRequiredService<IAuthorizationService>());
    }

    private static AIToolAccessContext CreateContext(string number)
    {
        return new AIToolAccessContext(
            Register(builder => builder.RequirePolicy<InvoicePolicy>()),
            new ClaimsPrincipal(new ClaimsIdentity("test")),
            new AIFunctionArguments { ["number"] = number },
            new ServiceCollection().BuildServiceProvider());
    }

    private sealed record Invoice(string Number);

    private sealed class OptionalInvoicePolicy : InvoicePolicy
    {
        public OptionalInvoicePolicy(IAuthorizationService authorizationService)
            : base(authorizationService)
        {
        }

        protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
        {
            return context.Arguments["number"] is null && await AuthorizationService.AuthorizeAsync(context.User, Permission);
        }
    }

    private class InvoicePolicy : AIToolRecordPolicy<Invoice>
    {
        public InvoicePolicy(IAuthorizationService authorizationService)
            : base(authorizationService)
        {
        }

        public override Permission Permission => _manageInvoices;

        protected override ValueTask<Invoice> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
        {
            var number = context.Arguments["number"] as string;

            return ValueTask.FromResult(number == "INV-1" ? new Invoice(number) : null);
        }

        protected override string GetRefusal(AIToolAccessContext context)
        {
            return $"The user has no invoice with the number '{context.Arguments["number"]}'.";
        }
    }

    private sealed class TestTool : AIFunction
    {
        public override string Name => "test_tool";

        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>("ran");
    }
}
