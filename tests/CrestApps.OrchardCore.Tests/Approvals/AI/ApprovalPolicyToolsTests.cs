using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.AI;
using CrestApps.OrchardCore.Approvals.Core.Handlers;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Approvals.AI;

/// <summary>
/// <c>saveApprovalPolicy</c> and <c>deleteApprovalPolicy</c> write approval policies as Approvals › Policies does, with
/// Manage approval policies: the type is chosen once, the conditions are those the type opts into, the stages go through
/// the editor's rules and the policy handler's checks, and a stage fewer people can decide than it needs is saved with a
/// warning. Both ask for approval: who may approve money is a security setting, and a delete can't be undone.
/// </summary>
public sealed class ApprovalPolicyToolsTests
{
    [Fact]
    public async Task BothTools_RefuseACallerWhoIsNotSignedIn_OrWhoMayNotManagePolicies()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var existing = await fixture.AddAsync("ExpenseApproval");

        // Act
        var anonymous = await fixture.InvokeAsync(new SaveApprovalPolicyTool(), ApprovalsAIToolHarness.Anonymous(), Create("PayRun", "PayRunApproval"), [.. ApprovalsAIToolHarness.Admin, ApprovalsPermissions.ManageApprovalPolicies]);
        var save = await fixture.InvokeAsync(new SaveApprovalPolicyTool(), TestSecurity.User("pat"), Create("PayRun", "PayRunApproval"), ApprovalsAIToolHarness.Admin);
        var delete = await fixture.InvokeAsync(new DeleteApprovalPolicyTool(), TestSecurity.User("pat"), new() { ["id"] = existing.ItemId }, ApprovalsAIToolHarness.Admin);

        // Assert
        Assert.Equal(ApprovalsAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(SaveApprovalPolicyTool.NotPermitted, save);
        Assert.Equal(DeleteApprovalPolicyTool.NotPermitted, delete);
        Assert.Equal(["ExpenseApproval"], fixture.Catalog.Entries.Select(policy => policy.Name).ToArray());
    }

    [Fact]
    public async Task Save_CreatesAPolicyOfAType_WithItsConditionsAndStages_AsTheEditorWouldSaveIt()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var arguments = Create("PayRun", "PayRunApproval");

        arguments["title"] = "Pay run approval";
        arguments["minimumAmount"] = 1000m;
        arguments["currency"] = "usd";
        arguments["accessScope"] = "groupA";
        arguments["dueAfterHours"] = 48;
        arguments["stages"] = new object[]
        {
            new { title = " Manager ", approvers = new object[] { new { kind = "manager" } } },
            new { title = "Finance", requiredApprovals = 2, approvers = new object[] { new { kind = "Permission", value = " Finance " }, new { kind = "Role", value = "Payroll" } } },
        };

        // Act
        var result = ApprovalsAIToolHarness.Json(await fixture.SaveAsync(arguments));
        var policy = Assert.Single(fixture.Catalog.Entries);

        // Assert
        Assert.Equal("created", result.GetProperty("saved").GetString());
        Assert.Equal("The approval policy has been added.", result.GetProperty("message").GetString());
        Assert.Equal("PayRun", policy.Type);
        Assert.Equal("Pay run approval", policy.Title);
        Assert.Equal(1000m, policy.MinimumAmount);
        Assert.Equal("USD", policy.Currency);
        Assert.Equal("groupA", policy.AccessScope);
        Assert.Equal(48, policy.DueAfterHours);
        Assert.Empty(policy.Approvers);
        Assert.Equal(["Manager", "Finance"], policy.Stages.Select(stage => stage.Title).ToArray());
        Assert.Equal(ApproverRuleKinds.Manager, Assert.Single(policy.Stages[0].Approvers).Kind);
        Assert.Null(policy.Stages[0].Approvers[0].Value);
        Assert.Equal("Finance", policy.Stages[1].Approvers[0].Value);
        Assert.Equal(2, policy.Stages[1].RequiredApprovals);
        Assert.Equal(1, policy.RequiredApprovals);
        Assert.Equal(2, result.GetProperty("policy").GetProperty("stages").GetArrayLength());
        Assert.False(result.TryGetProperty("warnings", out _));
    }

    [Fact]
    public async Task Save_NeedsTheTypeOfANewPolicy_WhenTheSiteHasSeveral()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var arguments = Create(type: null, "SomePolicy");

        // Act
        var result = await fixture.SaveAsync(arguments);

        // Assert
        Assert.Equal("Nothing was saved: give the approval type of the new policy, one of: PayRun, Expense, Leave.", result);
        Assert.Empty(fixture.Catalog.Entries);
    }

    [Fact]
    public async Task Save_RefusesAnUnknownRuleKind_AConditionTheTypeDoesNotUse_AndAScopeItDoesNotOffer()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var unknownKind = Create("PayRun", "One");
        var leaveAmount = Create("Leave", "Two");
        var otherScope = Create("PayRun", "Three");

        unknownKind["stages"] = new object[] { new { approvers = new object[] { new { kind = "Astrologer" } } } };
        leaveAmount["minimumAmount"] = 5m;
        otherScope["accessScope"] = "groupZ";

        // Act
        var kind = await fixture.SaveAsync(unknownKind);
        var amount = await fixture.SaveAsync(leaveAmount);
        var scope = await fixture.SaveAsync(otherScope);

        // Assert
        Assert.Equal("Nothing was saved: 'Astrologer' at stage 1 is not a kind of approver rule. The kinds are: Manager, Permission, Role, Users.", kind);
        Assert.Equal("Nothing was saved: Policies of Leave aren't chosen by amount; leave out minimumAmount.", amount);
        Assert.Equal("Nothing was saved: 'groupZ' is not a scope of PayRun. The scopes are: groupA (Group A).", scope);
        Assert.Empty(fixture.Catalog.Entries);
    }

    [Fact]
    public async Task Save_RefusesWhatThePolicyHandlerRefuses_AndSavesNothing()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var tooMany = Create("PayRun", "PayRunApproval");
        var minAboveMax = Create("Expense", "ExpenseApproval");

        tooMany["stages"] = new object[] { new { requiredApprovals = 11, approvers = new object[] { new { kind = "Permission", value = "Finance" } } } };
        minAboveMax["minimumAmount"] = 500m;
        minAboveMax["maximumAmount"] = 100m;

        // Act
        var stages = await fixture.SaveAsync(tooMany);
        var amounts = await fixture.SaveAsync(minAboveMax);

        // Assert
        Assert.Equal("Nothing was saved: One to ten approvals can be required at stage 1.", stages);
        Assert.Equal("Nothing was saved: The least amount is more than the most amount.", amounts);
        Assert.Empty(fixture.Catalog.Entries);
    }

    [Fact]
    public async Task Save_ChangesOnlyWhatIsGiven_KeepsTheTypesOwnSettings_AndRefusesAnotherType()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var existing = await fixture.AddAsync("PayRunApproval", type: "PayRun");

        existing.Properties["PayRunConditions"] = new System.Text.Json.Nodes.JsonObject { ["EmployerId"] = "acme" };

        // Act
        var retyped = await fixture.SaveAsync(new() { ["id"] = existing.ItemId, ["type"] = "Expense" });
        var result = ApprovalsAIToolHarness.Json(await fixture.SaveAsync(new()
        {
            ["id"] = "PayRunApproval",
            ["title"] = "Payroll sign-off",
            ["stages"] = new object[] { new { title = "Finance", approvers = new object[] { new { kind = "Role", value = "Payroll" } } } },
        }));
        var stored = Assert.Single(fixture.Catalog.Entries);

        // Assert
        Assert.StartsWith("Nothing was saved: A policy's type is fixed once it is created; this one serves PayRun.", retyped, StringComparison.Ordinal);
        Assert.Equal("updated", result.GetProperty("saved").GetString());
        Assert.Equal("The approval policy has been updated. Requests already made keep the number of approvals they needed.", result.GetProperty("message").GetString());
        Assert.Same(existing, stored);
        Assert.Equal("Payroll sign-off", stored.Title);
        Assert.Equal("PayRun", stored.Type);
        Assert.Equal("Old description", stored.Description);
        Assert.Equal("Payroll", Assert.Single(Assert.Single(stored.Stages).Approvers).Value);
        Assert.Equal("acme", Assert.IsType<System.Text.Json.Nodes.JsonObject>(stored.Properties["PayRunConditions"])["EmployerId"]?.GetValue<string>());
    }

    [Fact]
    public async Task Save_RefusesANameAnotherPolicyHas()
    {
        // Arrange
        var fixture = new PolicyFixture();

        await fixture.AddAsync("ExpenseApproval", type: "Expense");

        // Act
        var result = await fixture.SaveAsync(Create("Expense", "ExpenseApproval"));

        // Assert
        Assert.Equal("Nothing was saved: Another policy already has the name 'ExpenseApproval'.", result);
        Assert.Single(fixture.Catalog.Entries);
    }

    [Fact]
    public async Task Save_WarnsOfAStageFewerPeopleCanDecideThanItNeeds_AndSavesIt()
    {
        // Arrange: four people hold Finance.
        var fixture = new PolicyFixture();
        var arguments = Create("Expense", "ExpenseApproval");

        arguments["stages"] = new object[] { new { requiredApprovals = 5, approvers = new object[] { new { kind = "Permission", value = "Finance" } } } };

        // Act
        var result = ApprovalsAIToolHarness.Json(await fixture.SaveAsync(arguments));

        // Assert
        Assert.Equal("created", result.GetProperty("saved").GetString());
        Assert.Equal("Stage 1 needs 5 approvals, but only 4 can decide under its rules today. Requests can't pass it until more people can.", Assert.Single(result.GetProperty("warnings").EnumerateArray()).GetString());
        Assert.Single(fixture.Catalog.Entries);
    }

    [Fact]
    public async Task Delete_RemovesAPolicyByIdOrName_AndSaysHowManyRequestsAreStillWaitingUnderIt()
    {
        // Arrange
        var fixture = new PolicyFixture();
        var expense = await fixture.AddAsync("ExpenseApproval", type: "Expense");
        var payRun = await fixture.AddAsync("PayRunApproval", type: "PayRun");

        await fixture.Context.Store.CreateAsync(new ApprovalRequest { ItemId = "r1", PolicyId = payRun.ItemId, SubjectKind = "PayRun", Status = ApprovalStatus.Pending }, TestContext.Current.CancellationToken);

        // Act
        var unknown = await fixture.DeleteAsync("Nope");
        var byName = ApprovalsAIToolHarness.Json(await fixture.DeleteAsync("PayRunApproval"));
        var byId = ApprovalsAIToolHarness.Json(await fixture.DeleteAsync(expense.ItemId));

        // Assert
        Assert.Equal("Nothing was deleted: no approval policy has the ID or name 'Nope'. Use listRecords with the kind approvalPolicy to find it.", unknown);
        Assert.True(byName.GetProperty("deleted").GetBoolean());
        Assert.Equal(1, byName.GetProperty("waitingRequests").GetInt32());
        Assert.Equal("The approval policy has been removed. The 1 request(s) still waiting under it keep the stages they were made with.", byName.GetProperty("message").GetString());
        Assert.Equal(0, byId.GetProperty("waitingRequests").GetInt32());
        Assert.Empty(fixture.Catalog.Entries);
    }

    [Fact]
    public void TheTools_AreRegisteredWithTheirTexts_AndAskForApproval()
    {
        // Act
        var tools = ApprovalsAIToolHarness.GetTools();
        var save = tools[SaveApprovalPolicyTool.TheName];
        var delete = tools[DeleteApprovalPolicyTool.TheName];

        // Assert
        Assert.Equal("Save Approval Policy", save.Title);
        Assert.Equal("Delete Approval Policy", delete.Title);
        Assert.All(new[] { save, delete }, tool =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("Approvals", tool.Category);
            Assert.True(tool.IsSelectable());
            Assert.True(tool.RequiresApproval);
        });
    }

    private static Dictionary<string, object> Create(string type, string name)
    {
        var arguments = new Dictionary<string, object>
        {
            ["name"] = name,
            ["stages"] = new object[] { new { title = "Finance", approvers = new object[] { new { kind = "Permission", value = "Finance" } } } },
        };

        if (type is not null)
        {
            arguments["type"] = type;
        }

        return arguments;
    }

    /// <summary>
    /// The policies in memory behind the real catalog manager and policy handler, three approval types (PayRun chosen by
    /// amount and scope, Expense by amount, Leave by type alone), four approver rule kinds and the test context's
    /// directory, in which four people hold Finance.
    /// </summary>
    private sealed class PolicyFixture
    {
        public PolicyFixture()
        {
            var clock = new Mock<IClock>();

            clock.SetupGet(entry => entry.UtcNow).Returns(() => Context.Now);

            Providers =
            [
                Provider(ApproverRuleKinds.Permission, needsValue: true),
                Provider(ApproverRuleKinds.Role, needsValue: true),
                Provider(ApproverRuleKinds.Users, needsValue: true),
                Provider(ApproverRuleKinds.Manager, needsValue: false),
            ];
            Manager = new NamedCatalogManager<ApprovalPolicy>(
                Catalog,
                [new ApprovalPolicyHandler(clock.Object, Providers, RecipeRoundTrip.Localizer<ApprovalPolicyHandler>())],
                Mock.Of<ILogger<NamedCatalogManager<ApprovalPolicy>>>());
        }

        public ApprovalsTestContext Context { get; } = new();

        public InMemoryNamedCatalog<ApprovalPolicy> Catalog { get; } = new();

        public INamedCatalogManager<ApprovalPolicy> Manager { get; }

        public IApproverRuleProvider[] Providers { get; }

        public async Task<ApprovalPolicy> AddAsync(string name, string type = "Expense")
        {
            var policy = new ApprovalPolicy
            {
                ItemId = "policy-" + name,
                Name = name,
                Type = type,
                Title = name,
                Description = "Old description",
                Stages = [new ApprovalStage { Title = "Finance", Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "Finance" }] }],
            };

            await Catalog.CreateAsync(policy, TestContext.Current.CancellationToken);

            return policy;
        }

        public Task<string> SaveAsync(Dictionary<string, object> arguments)
            => InvokeAsync(new SaveApprovalPolicyTool(), TestSecurity.User("ada"), arguments, [.. ApprovalsAIToolHarness.Admin, ApprovalsPermissions.ManageApprovalPolicies]);

        public Task<string> DeleteAsync(string id)
            => InvokeAsync(new DeleteApprovalPolicyTool(), TestSecurity.User("ada"), new() { ["id"] = id }, [.. ApprovalsAIToolHarness.Admin, ApprovalsPermissions.ManageApprovalPolicies]);

        public Task<string> InvokeAsync(ApprovalsAIToolBase tool, ClaimsPrincipal user, Dictionary<string, object> arguments, Permission[] grants)
            => ApprovalsAIToolHarness.InvokeAsync(
                tool,
                ApprovalsAIToolHarness.Services(Context, user, services =>
                {
                    services.AddSingleton(Manager);
                    services.AddSingleton<IApprovalTypeCatalog>(new PolicyTypes());
                    services.AddSingleton<IApproverDirectory>(Context.Directory);

                    foreach (var provider in Providers)
                    {
                        services.AddSingleton(provider);
                    }
                }, grants),
                arguments.ToDictionary(pair => pair.Key, pair => (object)JsonSerializer.SerializeToElement(pair.Value)));

        private static IApproverRuleProvider Provider(string name, bool needsValue)
            => Mock.Of<IApproverRuleProvider>(provider => provider.Name == name && provider.NeedsValue == needsValue);
    }

    private sealed class PolicyTypes : IApprovalTypeCatalog
    {
        private static readonly ApprovalType[] _types =
        [
            new() { Name = "PayRun", Conditions = ApprovalConditions.Amount | ApprovalConditions.Scope },
            new() { Name = "Expense", Conditions = ApprovalConditions.Amount },
            new() { Name = "Leave", Conditions = ApprovalConditions.None },
        ];

        public IReadOnlyList<ApprovalType> List()
            => _types;

        public ApprovalType Find(string name)
            => _types.FirstOrDefault(type => string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase));

        public IApprovalTypeHandler GetHandler(string name)
            => new ScopedHandler();
    }

    private sealed class ScopedHandler : ApprovalTypeHandlerBase
    {
        public override Task<IReadOnlyList<ApprovalScope>> GetScopesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ApprovalScope>>([new ApprovalScope("groupA", "Group A")]);
    }
}
